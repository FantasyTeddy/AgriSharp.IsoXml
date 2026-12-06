using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Internal;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.DataDictionary;

/// <summary>Looks up DDIs in a data dictionary.</summary>
/// <remarks>
/// The interface has this one method and will keep it alone, so implementations do not break; other lookups are
/// offered elsewhere, e.g. <see cref="DdiDictionary.Entries"/>.
/// </remarks>
#pragma warning disable CA1711 // "Data dictionary" is the standard's name (ISO 11783-11); not an IDictionary.
public interface IDdiDictionary
#pragma warning restore CA1711
{
    /// <summary>Finds the entry of a DDI.</summary>
    /// <param name="ddi">The DDI.</param>
    /// <param name="device">
    /// The device that uses the DDI, if known. Proprietary DDIs (<see cref="IsoDdi.IsProprietary"/>) mean different
    /// things for different manufacturers; an implementation that knows some can tell them apart by the device, e.g. by
    /// <see cref="IsoName.ManufacturerCode"/> of <see cref="IsoDevice.ClientName"/>.
    /// </param>
    /// <returns>The entry, or <see langword="null"/> if the dictionary does not know the DDI.</returns>
    DdiEntry? Find(IsoDdi ddi, IsoDevice? device = null);
}

/// <summary>
/// The data dictionary of standard DDIs, loaded from the isobus.net export with <see cref="LoadIsobusNetExportAsync"/>.
/// </summary>
/// <remarks>
/// It answers standard DDIs only: <see cref="Find"/> returns <see langword="null"/> for proprietary DDIs and the
/// reserved DDI. For proprietary DDIs, or entries from another source, implement <see cref="IDdiDictionary"/> and chain
/// it with <see cref="Combine"/>.
/// </remarks>
#pragma warning disable CA1711 // "Data dictionary" is the standard's name (ISO 11783-11); not an IDictionary.
public sealed class DdiDictionary : IDdiDictionary
#pragma warning restore CA1711
{
    private readonly Dictionary<IsoDdi, DdiEntry> _byDdi;

    // Entries with distinct DDIs, as the export reader returns them.
    internal DdiDictionary(IEnumerable<DdiEntry> entries, string? version)
    {
        _byDdi = entries.ToDictionary(e => e.Ddi);
        Entries = _byDdi.Values.OrderBy(e => e.Ddi).ToList().AsReadOnly();
        Version = version;
    }

    /// <summary>The version of the data, e.g. <c>2026101901</c> for the export of that date, if known.</summary>
    public string? Version { get; }

    /// <summary>The entries, ordered by DDI.</summary>
    public IReadOnlyList<DdiEntry> Entries { get; }

    /// <inheritdoc/>
    /// <remarks>The device is not used: this dictionary holds standard DDIs only.</remarks>
    public DdiEntry? Find(IsoDdi ddi, IsoDevice? device = null) =>
        !ddi.IsProprietary && !ddi.IsReserved && _byDdi.TryGetValue(ddi, out var entry) ? entry : null;

    /// <summary>Chains dictionaries: a lookup asks each in turn and returns the first entry found.</summary>
    /// <param name="dictionaries">The dictionaries, in the order to ask them.</param>
    public static IDdiDictionary Combine(params IDdiDictionary[] dictionaries)
    {
        Guard.NotNull(dictionaries);
        foreach (var dictionary in dictionaries)
        {
            Guard.NotNull(dictionary);
        }

        return new CombinedDictionary((IDdiDictionary[])dictionaries.Clone());
    }

    /// <summary>
    /// Reads the text export of the ISO 11783-11 data dictionary, which users download from isobus.net (the complete
    /// export in TXT format).
    /// </summary>
    /// <remarks>
    /// The format is not specified; the reader follows the export as published (version 2026101901): one block per
    /// DDI starting with <c>DD Entity:</c>, fixed field names in a fixed order, and numbers with a decimal comma. All
    /// problems are reported as warnings: a field that cannot be read is left empty; if a field name is missing, the
    /// fields from the one before it on are left empty; an entry without a readable DDI is skipped; of a DDI listed
    /// twice, the first entry is kept. The entry for the proprietary range (<c>DD Entity: 57344 65534</c>) is not an
    /// entry of one DDI and is left out.
    /// </remarks>
    /// <param name="stream">The export, UTF-8 encoded. It is left open.</param>
    /// <param name="cancellationToken">
    /// The cancellation token. On .NET Standard it is checked between lines only, not while a line is being read.
    /// </param>
    /// <returns>The dictionary and the problems found.</returns>
    /// <exception cref="IsoXmlFormatException">The stream holds no <c>DD Entity</c> block.</exception>
    public static async Task<DdiLoadResult> LoadIsobusNetExportAsync(Stream stream, CancellationToken cancellationToken = default)
    {
        Guard.NotNull(stream);
        using var reader = new StreamReader(stream, System.Text.Encoding.UTF8, detectEncodingFromByteOrderMarks: true, bufferSize: 4096, leaveOpen: true);
        var lines = new List<string>();
#if NET
        while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line)
#else
        while (await reader.ReadLineAsync().ConfigureAwait(false) is { } line)
#endif
        {
            cancellationToken.ThrowIfCancellationRequested();
            lines.Add(line);
        }

        cancellationToken.ThrowIfCancellationRequested();
        var (entries, version, diagnostics) = IsobusNetExportParser.Parse(lines);
        return new DdiLoadResult(new DdiDictionary(entries, version), diagnostics);
    }

    private sealed class CombinedDictionary(IDdiDictionary[] dictionaries) : IDdiDictionary
    {
        public DdiEntry? Find(IsoDdi ddi, IsoDevice? device = null)
        {
            foreach (var dictionary in dictionaries)
            {
                if (dictionary.Find(ddi, device) is { } entry)
                {
                    return entry;
                }
            }

            return null;
        }
    }
}

/// <summary>The result of loading a data dictionary.</summary>
public sealed class DdiLoadResult : IsoXmlResult
{
    internal DdiLoadResult(DdiDictionary dictionary, IReadOnlyList<Diagnostic> diagnostics)
        : base(diagnostics)
    {
        Dictionary = dictionary;
    }

    /// <summary>The loaded dictionary.</summary>
    public DdiDictionary Dictionary { get; }

    /// <summary>Throws an <see cref="IsoXmlDiagnosticsException"/> if loading reported errors; otherwise returns this result.</summary>
    public DdiLoadResult ThrowIfErrors()
    {
        ThrowIfErrorsCore("Loading the data dictionary");
        return this;
    }
}
