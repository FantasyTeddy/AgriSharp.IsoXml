using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Geometry;
using AgriSharp.IsoXml.Internal;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml;

public sealed partial class TaskDataSet
{
    // The last point file written for each point, so that it stays the point's own before the point is added.
    private readonly ConditionalWeakTable<IsoPoint, string> _pointFiles = new();

    /// <summary>
    /// Reads the points of a list in order, with the points of its binary point files (version 4) in their place: the
    /// points of a line string (<see cref="IsoLineString.Points"/>) or those a partfield holds itself
    /// (<see cref="IsoPartfield.Points"/>); e.g. <c>foreach (var p in await set.ReadPointsAsync(lineString.Points))
    /// Use(p.Latitude, p.Longitude);</c>.
    /// </summary>
    /// <remarks>
    /// Each record is complete: a point of a file has the values the file holds and the other values of the element
    /// that names the file. A point without a readable position is left out, as is a point that names a file but writes
    /// no attribute empty (what the file holds is then unknown), and a file that ends within a point gives its whole
    /// points; each is reported in <see cref="PointList.Diagnostics"/>.
    /// </remarks>
    /// <param name="points">The points of a line string or partfield of the set's task data.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The points.</returns>
    /// <exception cref="ArgumentException">The list is not part of the set's task data.</exception>
    /// <exception cref="IsoXmlFormatException">A point names a binary point file that the set lacks or that cannot be read.</exception>
    /// <exception cref="IsoXmlLimitExceededException">A file is larger than <see cref="LoadOptions.MaxSetSize"/> allows.</exception>
    /// <exception cref="IOException">A file cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">A file cannot be read, as access to it is denied.</exception>
    /// <exception cref="InvalidOperationException">The set was loaded from a stream that is now closed.</exception>
    public async Task<PointList> ReadPointsAsync(IsoList<IsoPoint> points, CancellationToken cancellationToken = default)
    {
        Guard.NotNull(points);
        CheckPartOfSet(points.Owner, nameof(points));
        return await ReadPointsCoreAsync(points, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Reads the binary point file (version 4) that a point names, exactly as the file holds it: each record has the
    /// values of the attributes the point writes empty, and no others. It is the counterpart of
    /// <see cref="SetPointFile"/>: <c>var records = await set.ReadPointFileAsync(point); set.SetPointFile(point,
    /// Change(records));</c>.
    /// </summary>
    /// <remarks>A file that ends within a point gives its whole points, reported in <see cref="PointList.Diagnostics"/>.</remarks>
    /// <param name="point">A point of the set's task data that names a binary point file.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The points of the file.</returns>
    /// <exception cref="ArgumentException">The point is not part of the set's task data, or names no file.</exception>
    /// <exception cref="IsoXmlFormatException">
    /// The set lacks the file or it cannot be read; the point writes no attribute empty, so that what its file holds is
    /// unknown; or the file does not hold both latitude and longitude (read such a file with
    /// <see cref="ReadPointsAsync"/>, which takes them from the point).
    /// </exception>
    /// <exception cref="IsoXmlLimitExceededException">The file is larger than <see cref="LoadOptions.MaxSetSize"/> allows.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The file cannot be read, as access to it is denied.</exception>
    /// <exception cref="InvalidOperationException">The set was loaded from a stream that is now closed.</exception>
    public async Task<PointList> ReadPointFileAsync(IsoPoint point, CancellationToken cancellationToken = default)
    {
        Guard.NotNull(point);
        CheckPartOfSet(point, nameof(point));
        if (!point.IsPointFile)
        {
            throw new ArgumentException("The point names no binary point file.", nameof(point));
        }

        var locate = Locator();
        var fields = FieldsOfPointFile(point, locate);
        if ((fields & (PointFileFields.Latitude | PointFileFields.Longitude)) != (PointFileFields.Latitude | PointFileFields.Longitude))
        {
            throw new IsoXmlFormatException(
                $"The point file '{point.FileName}.BIN' does not hold both latitude and longitude; read it with ReadPointsAsync, which takes them from {ElementLocation.Describe(point)}.",
                locate(point));
        }

        var diagnostics = new List<Diagnostic>();
        var points = await DecodePointFileAsync(point, fields, new PointRecord(0, 0), 0, diagnostics, cancellationToken).ConfigureAwait(false);
        return new PointList(points, [.. Enumerable.Repeat(point, points.Count)], diagnostics.AsReadOnly());
    }

    /// <summary>
    /// Stores points as the binary point file (version 4) of a point element: the file gets one record per point, and
    /// the element its file name, file length and an empty value for each attribute the file holds. Place the element
    /// among the points of a line string or partfield yourself, e.g. <c>var point = new IsoPoint { Type =
    /// IsoPointType.Other }; set.SetPointFile(point, records); lineString.Points.Add(point);</c>. Like every change to
    /// the set, it reaches storage with the next save.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Each value the records state goes into the file, so it must be stated in every record; latitude and longitude
    /// always are, and replace the element's own. Other values shared by all points are set on the element instead,
    /// and must not be stated in the records as well. The type, which the schema requires, comes from the records or the element; when
    /// the records drop a type the file held, the element is left without one, to be set next. An attribute that was empty but whose value the file no longer holds is left without a value.
    /// </para>
    /// <para>
    /// The element keeps its file name if it has one, else gets the next free one (<c>PNTnnnnn</c>). The layout is that
    /// of the implementations we know (the standard's description is not available to us): positions in 10⁻¹⁶
    /// degrees and accuracies in whole millimetres, rounded half away from zero. The file is the
    /// element's from then on, so it can be set again before the element is added; an element that is never added
    /// leaves its file in the set without any element naming it.
    /// </para>
    /// </remarks>
    /// <param name="point">
    /// A point of the set's task data, or one not part of any task data yet, e.g. a new point or one in a new line string.
    /// </param>
    /// <param name="records">The points.</param>
    /// <exception cref="ArgumentException">
    /// The point is part of another task data; a record is out of the range the schema allows (latitude −90 to 90,
    /// longitude −180 to 180, height −2147483647 to 2147483647, colour 0 to 254, accuracies 0 to 65, a defined type);
    /// a value is stated in some records but not all; a value is stated both in the records and on the point; or
    /// neither the records nor the point give the type, and the point's file did not hold it.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The set is not version 4, which binary point files need; or the point's file name cannot be a file of the set,
    /// is used by another element, or is the name of another file of the set; or the point has no file name and every
    /// name from PNT00001 to PNT99999 is taken.
    /// </exception>
    /// <exception cref="IsoXmlLimitExceededException">The file would be larger than .NET can hold in memory.</exception>
    public void SetPointFile(IsoPoint point, IEnumerable<PointRecord> records)
    {
        Guard.NotNull(point);
        Guard.NotNull(records);
        CheckNotOfOtherTaskData(point, nameof(point));

        var points = records.ToList();
        var fields = FieldsToStore(point, points);
        if (TaskData.VersionMajor != IsoVersion.V4)
        {
            throw new InvalidOperationException("Binary point files exist only in version 4; the set is not version 4.");
        }

        var size = (long)points.Count * PointFileFormat.RecordSize(fields);
        if (size > MaxArraySize)
        {
            throw new IsoXmlLimitExceededException($"The point file would have {size} bytes; more than .NET can hold in memory.");
        }

        var name = point.IsPointFile ? point.FileName! : FreePointName();
        CheckPointFileName(point, name + ".BIN");
        var content = PointFileFormat.Encode(points, fields);
        SetFileContent(name + ".BIN", f => f.Replace(new ArraySegment<byte>(content)));
        _pointFiles.Remove(point);
        _pointFiles.Add(point, name);

        point.FileName = name;
        point.FileLength = (uint)content.Length;
        foreach (var (field, attribute, _) in PointFileFormat.Layout)
        {
            if ((fields & field) != 0)
            {
                ClearPointValue(point, field);
                point.SetEmpty(attribute);
            }
            else if (point.IsEmpty(attribute))
            {
                point.ClearRawValue(attribute);
            }
        }
    }

    /// <summary>
    /// Reads the points of a list. With <paramref name="validation"/>, as validation reads them: problems with point files
    /// become diagnostics instead of exceptions, and <see cref="PointValidation.Complete"/> says whether every position
    /// was read.
    /// </summary>
    private async Task<PointList> ReadPointsCoreAsync(
        IsoList<IsoPoint> holder, CancellationToken cancellationToken, PointValidation? validation = null, Func<IsoElement, DiagnosticLocation>? locate = null)
    {
        locate ??= validation is null ? Locator() : validation.Locate;
        var diagnostics = new List<Diagnostic>();
        var result = new List<PointRecord>();
        var sources = new List<IsoPoint>();
        foreach (var point in holder.ToList())
        {
            var fields = point.FileFields;
            if (point.IsPointFile && fields == PointFileFields.None)
            {
                diagnostics.Add(Diagnostic.Create(
                    IsoXmlDiagnostics.PointFileLayoutUnknown, point, locate(point), ElementLocation.Describe(point), point.FileName + ".BIN"));
                validation?.Incomplete();
                continue;
            }

            PointFileFields? missing = (fields & PointFileFields.Latitude) == 0 && point.Latitude is null ? PointFileFields.Latitude
                : (fields & PointFileFields.Longitude) == 0 && point.Longitude is null ? PointFileFields.Longitude
                : null;
            if (missing is not null)
            {
                // Validation reports the missing or invalid attribute itself, with the structure.
                if (validation is null)
                {
                    diagnostics.Add(Diagnostic.Create(IsoXmlDiagnostics.PointWithoutPosition, point, locate(point), ElementLocation.Describe(point), missing));
                }

                validation?.Incomplete();
                continue;
            }

            var template = new PointRecord(point.Latitude ?? 0, point.Longitude ?? 0)
            {
                Type = point.Type,
                Height = point.Height,
                Colour = point.Colour,
                HorizontalAccuracy = point.HorizontalAccuracy,
                VerticalAccuracy = point.VerticalAccuracy,
            };
            if (point.IsPointFile)
            {
                var points = validation is null
                    ? await DecodePointFileAsync(point, fields, template, result.Count, diagnostics, cancellationToken).ConfigureAwait(false)
                    : await DecodeForValidationAsync(point, fields, template, result.Count, diagnostics, validation, cancellationToken).ConfigureAwait(false);
                result.AddRange(points);
                sources.AddRange(Enumerable.Repeat(point, points.Count));
            }
            else
            {
                result.Add(template);
                sources.Add(point);
            }
        }

        return new PointList(result, sources, diagnostics.AsReadOnly());
    }

    /// <summary>
    /// Reads a point's file for validation: a file the set lacks or cannot use is left to the diagnostics about the set's
    /// files, one that cannot be read or is damaged is reported (<see cref="IsoXmlDiagnostics.PointFileNotRead"/>);
    /// either gives no points. A file that ends within a point or holds a position out of range leaves the positions incomplete.
    /// </summary>
    private async Task<List<PointRecord>> DecodeForValidationAsync(
        IsoPoint point,
        PointFileFields fields,
        PointRecord template,
        int offset,
        List<Diagnostic> diagnostics,
        PointValidation validation,
        CancellationToken cancellationToken)
    {
        if (FindReferencedFile(point.FileName + ".BIN") is not { IsAvailable: true } file)
        {
            validation.Incomplete();
            return [];
        }

        var reported = diagnostics.Count;
        List<PointRecord> points;
        try
        {
            points = await DecodePointFileAsync(point, fields, template, offset, diagnostics, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or IsoXmlLimitExceededException or IsoXmlFormatException)
        {
            // A format error here is in the content: a damaged zip entry, or a size or checksum that does not match.
            diagnostics.Add(Diagnostic.Create(IsoXmlDiagnostics.PointFileNotRead, FileLocation(file.RelativePath), file.RelativePath, e.Message.TrimEnd('.')));
            validation.Incomplete();
            return [];
        }

        if (diagnostics.Skip(reported).Any(d => d.Descriptor == IsoXmlDiagnostics.PointFileTruncated)
            || points.Any(p => !IsInRange(p, PointFileFields.Latitude) || !IsInRange(p, PointFileFields.Longitude)))
        {
            validation.Incomplete();
        }

        return points;
    }

    /// <summary>The fields a point's file holds; at least one, or what the file holds is unknown.</summary>
    private static PointFileFields FieldsOfPointFile(IsoPoint point, Func<IsoElement, DiagnosticLocation> locate)
    {
        var fields = PointFileFormat.FieldsOf(point);
        return fields != PointFileFields.None
            ? fields
            : throw new IsoXmlFormatException(
                $"{ElementLocation.Describe(point)} names the point file '{point.FileName}.BIN' but writes no attribute empty, so what the file holds is unknown.",
                locate(point));
    }

    /// <summary>Reads a point's file: its whole records over <paramref name="template"/>; a partial record is reported.</summary>
    private async Task<List<PointRecord>> DecodePointFileAsync(
        IsoPoint point, PointFileFields fields, PointRecord template, int offset, List<Diagnostic> diagnostics, CancellationToken cancellationToken)
    {
        var name = point.FileName + ".BIN";
        var file = FindReferencedFile(name)
            ?? throw new IsoXmlFormatException($"The set does not contain the point file '{name}'.", FileLocation(name));
        if (!file.IsAvailable)
        {
            throw new IsoXmlFormatException($"The point file '{file.RelativePath}' cannot be read: {file.UnavailableReason}", FileLocation(file.RelativePath));
        }

        ArraySegment<byte> content;
        var stream = await OpenContentAsync(file, session: null, budget: null, cancellationToken).ConfigureAwait(false);
        try
        {
            content = await ReadIntoMemoryAsync(file.RelativePath, stream, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            await stream.DisposeAsync().ConfigureAwait(false);
        }

        var size = PointFileFormat.RecordSize(fields);
        if (content.Count % size != 0)
        {
            diagnostics.Add(Diagnostic.Create(
                IsoXmlDiagnostics.PointFileTruncated, FileLocation(file.RelativePath), file.RelativePath, content.Count, size, content.Count % size));
        }

        var points = PointFileFormat.Decode(content.AsSpan(), fields, template);
        ReportValuesOutOfRange(file.RelativePath, FileLocation(file.RelativePath), points, offset, fields, diagnostics);
        return points;
    }

    /// <summary>
    /// The fields the records go into: latitude and longitude, and each other value every record states. Checks the
    /// records against the schema's ranges and the point's own values.
    /// </summary>
    private static PointFileFields FieldsToStore(IsoPoint point, List<PointRecord> records)
    {
        var fields = PointFileFields.Latitude | PointFileFields.Longitude;
        foreach (var (field, attribute, _) in PointFileFormat.Layout)
        {
            var stated = records.Count(p => IsStated(p, field));
            if (stated != 0 && stated != records.Count)
            {
                throw new ArgumentException(
                    $"The value of PNT.{attribute} is stated in {stated} of {records.Count} records; a point file holds a value for every point or for none.",
                    nameof(records));
            }

            if (stated != 0)
            {
                fields |= field;
            }

            // Latitude and longitude are always in the file, so the point's own are replaced, not ambiguous.
            if ((fields & field) != 0 && field is not (PointFileFields.Latitude or PointFileFields.Longitude) && HasPointValue(point, field))
            {
                throw new ArgumentException(
                    $"The value of PNT.{attribute} is set on the point and stated in the records; set a value shared by all records on the point only.",
                    nameof(point));
            }
        }

        for (var i = 0; i < records.Count; i++)
        {
            if (RangeProblem(records[i]) is { } problem)
            {
                throw new ArgumentException($"Record {i}: {problem}", nameof(records));
            }
        }

        // The type is required: from the records, else the point's own. A type the file held may be dropped, so that the
        // point gets one shared by all points next (the setter refuses it while the file holds it).
        if ((fields & PointFileFields.Type) == 0 && point.Type is null && (point.FileFields & PointFileFields.Type) == 0)
        {
            throw new ArgumentException(
                "The point has no type (PNT.A) and the records state none; set the point's Type, or state the type in every record.",
                nameof(point));
        }

        return fields;
    }

    private static bool IsStated(PointRecord point, PointFileFields field) => field switch
    {
        PointFileFields.Type => point.Type is not null,
        PointFileFields.Latitude or PointFileFields.Longitude => true,
        PointFileFields.Height => point.Height is not null,
        PointFileFields.Colour => point.Colour is not null,
        PointFileFields.HorizontalAccuracy => point.HorizontalAccuracy is not null,
        _ => point.VerticalAccuracy is not null,
    };

    private static bool HasPointValue(IsoPoint point, PointFileFields field) => field switch
    {
        PointFileFields.Type => point.Type is not null,
        PointFileFields.Latitude => point.Latitude is not null,
        PointFileFields.Longitude => point.Longitude is not null,
        PointFileFields.Height => point.Height is not null,
        PointFileFields.Colour => point.Colour is not null,
        PointFileFields.HorizontalAccuracy => point.HorizontalAccuracy is not null,
        _ => point.VerticalAccuracy is not null,
    };

    private static void ClearPointValue(IsoPoint point, PointFileFields field)
    {
        switch (field)
        {
            case PointFileFields.Type: point.Type = null; break;
            case PointFileFields.Latitude: point.Latitude = null; break;
            case PointFileFields.Longitude: point.Longitude = null; break;
            case PointFileFields.Height: point.Height = null; break;
            case PointFileFields.Colour: point.Colour = null; break;
            case PointFileFields.HorizontalAccuracy: point.HorizontalAccuracy = null; break;
            default: point.VerticalAccuracy = null; break;
        }
    }

    /// <summary>What is out of the schema's range in a record, or <see langword="null"/>.</summary>
    private static string? RangeProblem(PointRecord point)
    {
        foreach (var (field, _, _) in PointFileFormat.Layout)
        {
            if (IsStated(point, field) && !IsInRange(point, field))
            {
                var (minimum, maximum) = RangeOf(field);
                return string.Format(CultureInfo.InvariantCulture, "the {0} must be from {1} to {2}.", DiagnosticPhrases.InWords([field])[0], minimum, maximum);
            }
        }

        return null;
    }

    /// <summary>Whether a stated value is in the schema's range.</summary>
    private static bool IsInRange(PointRecord point, PointFileFields field)
    {
        if (field == PointFileFields.Type)
        {
            return IsoPointTypeConverter.IsDefined(point.Type!.Value);
        }

        double? value = field switch
        {
            PointFileFields.Latitude => point.Latitude,
            PointFileFields.Longitude => point.Longitude,
            PointFileFields.Height => point.Height,
            PointFileFields.Colour => point.Colour,
            PointFileFields.HorizontalAccuracy => point.HorizontalAccuracy,
            _ => point.VerticalAccuracy,
        };
        var (minimum, maximum) = RangeOf(field);
        return value is { } v && ValueFormat.IsFinite(v) && v >= minimum && v <= maximum;
    }

    /// <summary>The schema's range of a value; a test ties it to the point's attributes.</summary>
    internal static (long Minimum, long Maximum) RangeOf(PointFileFields field) => field switch
    {
        PointFileFields.Type => (1, 11),
        PointFileFields.Latitude => (-90, 90),
        PointFileFields.Longitude => (-180, 180),
        PointFileFields.Height => (-2147483647, 2147483647),
        PointFileFields.Colour => (0, 254),
        _ => (0, 65),
    };

    /// <summary>Reports, once per value, the points of a file whose value is outside the schema's range.</summary>
    private static void ReportValuesOutOfRange(
        string path, DiagnosticLocation location, List<PointRecord> points, int offset, PointFileFields fields, List<Diagnostic> diagnostics)
    {
        foreach (var (field, _, _) in PointFileFormat.Layout)
        {
            if ((fields & field) == 0)
            {
                continue;
            }

            var outside = points.Select((p, i) => (Point: p, Index: i)).Where(p => !IsInRange(p.Point, field)).ToList();
            if (outside.Count > 0)
            {
                diagnostics.Add(Diagnostic.Create(
                    IsoXmlDiagnostics.PointFileValueOutOfRange,
                    location,
                    path,
                    outside.Count,
                    field,
                    offset + outside[0].Index,
                    RangeOf(field).Minimum,
                    RangeOf(field).Maximum));
            }
        }
    }

    /// <summary>Checks that a point's file can be written without touching a file that belongs to something else.</summary>
    private void CheckPointFileName(IsoPoint point, string fileName)
    {
        if (FileNameProblem(fileName) is { } problem)
        {
            throw new InvalidOperationException(problem);
        }

        // The point's own file: one it names in the task data, or the last one written for it while not yet added.
        var own = _pointFiles.TryGetValue(point, out var written) && string.Equals(written + ".BIN", fileName, StringComparison.OrdinalIgnoreCase);
        foreach (var reference in FileReferencesOf(TaskData))
        {
            if (!string.Equals(reference.FileName, fileName, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!ReferenceEquals(reference.Element, point))
            {
                throw new InvalidOperationException($"The file '{fileName}' belongs to {ElementLocation.Describe(reference.Element)}.");
            }

            own = true;
        }

        if (!own && FindFile(fileName) is not null)
        {
            throw new InvalidOperationException($"The set already has a file '{fileName}' that is not the point's own.");
        }
    }

    /// <summary>Checks that an element is part of the set's task data or of no task data at all.</summary>
    private void CheckNotOfOtherTaskData(IsoElement element, string paramName)
    {
        var root = element;
        while (root.Parent is not null)
        {
            root = root.Parent;
        }

        if (root is IsoTaskData && !ReferenceEquals(root, TaskData))
        {
            throw new ArgumentException($"The {element.ElementCode} element is part of another task data.", paramName);
        }
    }

    /// <summary>Checks that an element is part of the set's task data.</summary>
    private void CheckPartOfSet(IsoElement element, string paramName)
    {
        var root = element;
        while (root.Parent is not null)
        {
            root = root.Parent;
        }

        if (!ReferenceEquals(root, TaskData))
        {
            throw new ArgumentException($"The {element.ElementCode} element is not part of the set's task data.", paramName);
        }
    }

    /// <summary>The name for a new point file (the schema's pattern is PNT and five digits), chosen as for TimeLogs.</summary>
    private string FreePointName() =>
        FreeNumberedName("PNT", PointsOf(TaskData).Where(p => p.IsPointFile).Select(p => p.FileName!), ".BIN");
}

/// <summary>How validation reads points: where it locates elements, and whether every position was read.</summary>
internal sealed class PointValidation(Func<IsoElement, DiagnosticLocation> locate)
{
    /// <summary>Whether every position of the list was read, so that measures of it are reliable.</summary>
    public bool Complete { get; private set; } = true;

    public DiagnosticLocation Locate(IsoElement element) => locate(element);

    public void Incomplete() => Complete = false;
}
