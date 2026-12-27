using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using AgriSharp.IsoXml.Internal;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.TimeLogs;

/// <summary>
/// The header of a TimeLog (<c>TLGnnnnn.XML</c>): which position fields and which values its records hold. Read it
/// with <see cref="TaskDataSet.OpenTimeLogAsync"/>, or create one to write a TimeLog.
/// </summary>
public sealed class TimeLogHeader
{
    /// <summary>
    /// The most value definitions a header created for writing can have. A record refers to a value by one byte and
    /// counts its values in one byte; the standard does not state a limit, and isoxml-go, which states that IO-Tool does
    /// the same, writes at most 255.
    /// </summary>
    public const int MaxValueDefinitions = 255;

    /// <summary>
    /// Creates a header for writing a TimeLog. The definitions are numbered in the order given, which is the order of
    /// the header's <c>DLV</c> elements.
    /// </summary>
    /// <param name="valueDefinitions">
    /// The values the records can hold, at most <see cref="MaxValueDefinitions"/>. A definition can belong to one header
    /// only.
    /// </param>
    /// <param name="position">
    /// The position fields of the records; <see langword="null"/> for none. <see cref="Position"/> shows the fixed
    /// values as the file holds them: decimals with 15 significant digits, latitude and longitude with at most the
    /// schema's nine fraction digits.
    /// </param>
    /// <exception cref="ArgumentException">
    /// A definition is <see langword="null"/>, listed twice or part of another header; there are more than
    /// <see cref="MaxValueDefinitions"/>; the position has fields but not the latitude, longitude and status, which the
    /// schema then requires; a fixed GPS time is not a whole number of milliseconds; or a fixed position value is outside
    /// the schema's range for its field.
    /// </exception>
    public TimeLogHeader(IEnumerable<TimeLogValueDefinition> valueDefinitions, TimeLogPositionLayout? position = null)
    {
        Guard.NotNull(valueDefinitions);
        var definitions = valueDefinitions.ToList();
        if (definitions.Count > MaxValueDefinitions)
        {
            throw new ArgumentException(
                $"A header can have at most {MaxValueDefinitions} value definitions; {definitions.Count} were given.", nameof(valueDefinitions));
        }

        var seen = new HashSet<TimeLogValueDefinition>();
        foreach (var definition in definitions)
        {
            if (definition is null)
            {
                throw new ArgumentException("The value definitions contain null.", nameof(valueDefinitions));
            }

            if (definition.Header is not null || !seen.Add(definition))
            {
                throw new ArgumentException($"The value definition '{definition}' is already part of a header; create a new one.", nameof(valueDefinitions));
            }
        }

        position ??= new TimeLogPositionLayout();
        if (PositionProblem(position) is { } problem)
        {
            throw new ArgumentException(problem, nameof(position));
        }

        for (var i = 0; i < definitions.Count; i++)
        {
            definitions[i].Attach(this, i);
        }

        // The header shows the fixed values as the file holds them.
        (LoggedFields, FixedFields, FixedPosition) = (position.LoggedFields, position.FixedFields, position.FixedValues);
        Position = TimeLogPositionLayout.From(LoggedFields, FixedFields, FixedPosition);
        ValueDefinitions = definitions.AsReadOnly();
    }

    /// <summary>A header read from a file, as it is.</summary>
    internal TimeLogHeader(TimeLogPositionFields logged, TimeLogPositionFields fixedFields, FixedPositionValues fixedValues, List<TimeLogValueDefinition> values)
    {
        Position = TimeLogPositionLayout.From(logged, fixedFields, fixedValues);
        ValueDefinitions = values.AsReadOnly();
        foreach (var definition in values)
        {
            definition.Attach(this, definition.Index);
        }

        (LoggedFields, FixedFields, FixedPosition) = (logged, fixedFields, fixedValues);
    }

    /// <summary>
    /// The position fields of the records: for each, whether it is absent, logged or fixed, with the fixed values as the
    /// file holds them.
    /// </summary>
    public TimeLogPositionLayout Position { get; }

    /// <summary>
    /// The values a record can hold (the header's <c>DLV</c> elements), in header order; a record refers to them by
    /// their index.
    /// </summary>
    public IReadOnlyList<TimeLogValueDefinition> ValueDefinitions { get; }

    internal TimeLogPositionFields LoggedFields { get; }

    internal TimeLogPositionFields FixedFields { get; }

    internal FixedPositionValues FixedPosition { get; }

    /// <summary>
    /// Whether the header, as read from its file, gives values for the time, latitude, longitude and status and leaves
    /// no position field to the records: sets of versions before 3 do so although the records hold them all
    /// (see <see cref="TimeLogFormat.StartsWithEveryField"/>).
    /// </summary>
    internal bool StatesTimeAndPosition { get; init; }

    /// <summary>The header with the same value definitions, but every position field logged in the records. It takes over the definitions: this header is not to be used afterwards.</summary>
    internal TimeLogHeader WithEveryFieldLogged() =>
        new(TimeLogFormat.EveryField, TimeLogPositionFields.None, default, [.. ValueDefinitions]);

    /// <summary>
    /// The first way the header breaks the schema, so that it cannot be written, or <see langword="null"/>. Only a
    /// header read from a file can: one created with the constructor was checked then.
    /// </summary>
    internal string? WriteProblem
    {
        get
        {
            foreach (var definition in ValueDefinitions)
            {
                if (definition.Ddi is null || definition.DeviceElementId is null)
                {
                    return $"The value definition '{definition}' has no valid DDI or device element ID, which the schema requires.";
                }
            }

            // A fixed latitude or longitude read with more than the schema's nine fraction digits is written rounded to
            // them (FixedText), as a created header holds it.
            return PositionProblem(Position);
        }
    }

    /// <summary>Throws if the header cannot be written (see <see cref="WriteProblem"/>).</summary>
    internal void ThrowIfNotWritable(string paramName)
    {
        if (WriteProblem is { } problem)
        {
            throw new ArgumentException("The header cannot be written: " + problem, paramName);
        }
    }

    /// <summary>
    /// Writes the header as XML (UTF-8), as the file <c>TLGnnnnn.XML</c> next to the binary file. The stream stays
    /// open.
    /// </summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <exception cref="InvalidOperationException">
    /// The header was read from a file and breaks the schema, e.g. a value definition without a valid DDI, a position
    /// without the latitude, longitude or status. A fixed latitude or longitude read with more than nine fraction digits
    /// is written rounded to nine, as the schema allows.
    /// </exception>
    public async Task WriteXmlAsync(Stream stream, CancellationToken cancellationToken = default)
    {
        Guard.NotNull(stream);
        if (WriteProblem is { } problem)
        {
            throw new InvalidOperationException("The header cannot be written: " + problem);
        }

        var bytes = ToXml();
        await stream.WriteChunkAsync(bytes, 0, bytes.Length, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The header as XML: <c>TIM</c> with the schema's fixed attributes, the <c>PTN</c> if any field is present, and the <c>DLV</c> elements.</summary>
    internal byte[] ToXml()
    {
        var settings = new XmlWriterSettings
        {
            Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            Indent = true,
            IndentChars = "  ",
            NewLineChars = "\r\n",
            CloseOutput = false,
        };

        using var output = new MemoryStream();
        using (var writer = XmlWriter.Create(output, settings))
        {
            writer.WriteStartDocument();

            // Schema: TIM.A is required and must be empty in a TimeLog header; TIM.D must be 4 (effective).
            writer.WriteStartElement("TIM");
            writer.WriteAttributeString("A", string.Empty);
            writer.WriteAttributeString("D", "4");
            if (!Position.IsEmpty)
            {
                writer.WriteStartElement("PTN");
                foreach (var (attribute, field, _) in TimeLogFormat.Layout)
                {
                    switch (Position.StateOf(field))
                    {
                        case TimeLogFieldState.Logged:
                            writer.WriteAttributeString(attribute, string.Empty);
                            break;
                        case TimeLogFieldState.Fixed:
                            writer.WriteAttributeString(attribute, FixedText(field));
                            break;
                        default:
                            break;
                    }
                }

                writer.WriteEndElement();
            }

            foreach (var definition in ValueDefinitions)
            {
                // Schema: DLV.B is required and must be empty in a TimeLog header.
                writer.WriteStartElement("DLV");
                writer.WriteAttributeString("A", definition.Ddi?.ToString() ?? string.Empty);
                writer.WriteAttributeString("B", string.Empty);
                writer.WriteAttributeString("C", definition.DeviceElementId?.ToString() ?? string.Empty);
                WriteOptional(writer, "D", definition.Pgn);
                WriteOptional(writer, "E", definition.PgnStartBit);
                WriteOptional(writer, "F", definition.PgnStopBit);
                writer.WriteEndElement();
            }

            writer.WriteEndElement();
            writer.WriteEndDocument();
        }

        return output.ToArray();
    }

    private static void WriteOptional(XmlWriter writer, string attribute, uint? value)
    {
        if (value is { } v)
        {
            writer.WriteAttributeString(attribute, v.ToString(CultureInfo.InvariantCulture));
        }
    }

    /// <summary>The first way <paramref name="position"/> breaks the schema, or <see langword="null"/>.</summary>
    private static string? PositionProblem(TimeLogPositionLayout position)
    {
        // Schema: if the PTN element is present, its attributes A, B and D are required.
        if (!position.IsEmpty
            && (position.Latitude.State == TimeLogFieldState.Absent
                || position.Longitude.State == TimeLogFieldState.Absent
                || position.PositionStatus.State == TimeLogFieldState.Absent))
        {
            return "A position with any field must have the latitude, longitude and status, logged or fixed, as the schema requires.";
        }

        // The ranges are the schema's.
        static string OutOfRange(string field, object value) =>
            string.Format(CultureInfo.InvariantCulture, "The fixed {0} {1} is outside the schema's range.", field, value);

        return position switch
        {
            { Latitude.FixedValue: { } latitude } when !TimeLogFormat.IsLatitude(latitude) => OutOfRange("latitude", latitude),
            { Longitude.FixedValue: { } longitude } when !TimeLogFormat.IsLongitude(longitude) => OutOfRange("longitude", longitude),
            { PositionStatus.FixedValue: { } status } when !TimeLogFormat.IsStatus((byte)status) => OutOfRange("status", (byte)status),
            { Pdop.FixedValue: { } pdop } when !TimeLogFormat.IsDop(pdop) => OutOfRange("PDOP", pdop),
            { Hdop.FixedValue: { } hdop } when !TimeLogFormat.IsDop(hdop) => OutOfRange("HDOP", hdop),
            { Satellites.FixedValue: { } satellites } when !TimeLogFormat.IsSatellites(satellites) => OutOfRange("number of satellites", satellites),
            { GpsUtcTime.FixedValue: { } time } when time.Ticks % TimeSpan.TicksPerMillisecond != 0 =>
                string.Format(CultureInfo.InvariantCulture, "The fixed GPS time {0} is not a whole number of milliseconds.", time),
            { GpsUtcTime.FixedValue: { } time } when time < TimeSpan.Zero || !TimeLogFormat.IsGpsTime(TimeLogFormat.Milliseconds(time)) =>
                OutOfRange("GPS time", time),
            { GpsUtcDate.FixedValue: { } date }
                when date.Kind != DateTimeKind.Utc || date.TimeOfDay != TimeSpan.Zero || !TimeLogFormat.IsGpsDate(TimeLogFormat.DaysOf(date)) =>
                OutOfRange("GPS date (a UTC date without time of day, from 1980-01-01)", date.ToString("o", CultureInfo.InvariantCulture)),
            _ => null,
        };
    }

    private string FixedText(TimeLogPositionFields field)
    {
        var culture = CultureInfo.InvariantCulture;
        var values = FixedPosition;

        // Decimals are written without exponent, as xs:decimal requires; the latitude and longitude with at most the
        // schema's nine fraction digits.
        return field switch
        {
            TimeLogPositionFields.North => TimeLogFormat.DecimalText(values.North, 9),
            TimeLogPositionFields.East => TimeLogFormat.DecimalText(values.East, 9),
            TimeLogPositionFields.Up => values.Up.ToString(culture),
            TimeLogPositionFields.Status => values.Status.ToString(culture),
            TimeLogPositionFields.Pdop => TimeLogFormat.DecimalText(values.Pdop),
            TimeLogPositionFields.Hdop => TimeLogFormat.DecimalText(values.Hdop),
            TimeLogPositionFields.Satellites => values.Satellites.ToString(culture),
            TimeLogPositionFields.GpsUtcTime => values.GpsUtcTime.ToString(culture),
            _ => values.GpsUtcDate.ToString(culture),
        };
    }
}

/// <summary>A value that records of a TimeLog can hold: a data log value (<c>DLV</c>) of the header.</summary>
public sealed class TimeLogValueDefinition
{
    private readonly uint? _pgn;
    private readonly byte? _pgnStartBit;
    private readonly byte? _pgnStopBit;

    /// <summary>
    /// Creates a definition for writing a TimeLog: the value of <paramref name="ddi"/> that the device element
    /// <paramref name="deviceElementId"/> logs. Pass it to a <see cref="TimeLogHeader"/>, which numbers it.
    /// </summary>
    /// <param name="ddi">The data dictionary identifier.</param>
    /// <param name="deviceElementId">The ID of a device element (<c>DET</c>) of the task data, e.g. <c>DET1</c>.</param>
    /// <exception cref="ArgumentException"><paramref name="deviceElementId"/> is not the ID of a device element.</exception>
    public TimeLogValueDefinition(IsoDdi ddi, IsoId deviceElementId)
    {
        if (!string.Equals(deviceElementId.TypeCode, "DET", StringComparison.Ordinal))
        {
            throw new ArgumentException($"'{deviceElementId}' is not the ID of a device element (DET).", nameof(deviceElementId));
        }

        Index = -1;
        Ddi = ddi;
        DeviceElementId = deviceElementId;
    }

    /// <summary>A definition read from a header, as it is.</summary>
    internal TimeLogValueDefinition(int index, IsoDdi? ddi, IsoId? deviceElementId, uint? pgn, byte? pgnStartBit, byte? pgnStopBit)
    {
        Index = index;
        Ddi = ddi;
        DeviceElementId = deviceElementId;
        _pgn = pgn;
        _pgnStartBit = pgnStartBit;
        _pgnStopBit = pgnStopBit;
    }

    /// <summary>
    /// The index by which records refer to the value: its position among the header's DLV elements; -1 until the
    /// definition is passed to a header.
    /// </summary>
    public int Index { get; private set; }

    /// <summary>
    /// The data dictionary identifier (DDI) of the value, or <see langword="null"/> if the header's is not valid.
    /// ISO: DLV.A <c>ProcessDataDDI</c>.
    /// </summary>
    public IsoDdi? Ddi { get; }

    /// <summary>
    /// The ID of the device element that logged the value, e.g. <c>DET1</c>, or <see langword="null"/> if the
    /// header's is not valid. ISO: DLV.C <c>DeviceElementIdRef</c>.
    /// </summary>
    public IsoId? DeviceElementId { get; }

    /// <summary>The parameter group number of a value logged from a PGN, if any; at most 262143. ISO: DLV.D <c>DataLogPGN</c>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is above the schema's maximum.</exception>
    public uint? Pgn
    {
        get => _pgn;
        init => _pgn = value is null or <= 262_143 ? value : throw new ArgumentOutOfRangeException(nameof(value), value, "A PGN is at most 262143.");
    }

    /// <summary>The first bit of the value in the PGN, if any; at most 63. ISO: DLV.E <c>DataLogPGNStartBit</c>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is above the schema's maximum.</exception>
    public byte? PgnStartBit
    {
        get => _pgnStartBit;
        init => _pgnStartBit = value is null or <= 63 ? value : throw new ArgumentOutOfRangeException(nameof(value), value, "A PGN bit is at most 63.");
    }

    /// <summary>The last bit of the value in the PGN, if any; at most 63. ISO: DLV.F <c>DataLogPGNStopBit</c>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is above the schema's maximum.</exception>
    public byte? PgnStopBit
    {
        get => _pgnStopBit;
        init => _pgnStopBit = value is null or <= 63 ? value : throw new ArgumentOutOfRangeException(nameof(value), value, "A PGN bit is at most 63.");
    }

    /// <summary>The header the definition belongs to, once it is part of one.</summary>
    internal TimeLogHeader? Header { get; private set; }

    /// <inheritdoc/>
    public override string ToString() =>
        "DLV " + (Index >= 0 ? Index.ToString(CultureInfo.InvariantCulture) : "?") + ": DDI "
        + (Ddi is { } ddi ? ddi.ToString() : "?")
        + " (" + (DeviceElementId?.ToString() ?? "?") + ")";

    internal void Attach(TimeLogHeader header, int index)
    {
        Header = header;
        Index = index;
    }
}
