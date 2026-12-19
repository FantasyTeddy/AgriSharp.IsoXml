namespace AgriSharp.IsoXml;

/// <summary>Options for loading a task data set with <c>TaskDataSet.LoadAsync</c>.</summary>
public sealed record LoadOptions
{
    /// <summary>The default options.</summary>
    public static LoadOptions Default { get; } = new();

    /// <summary>
    /// Whether loading fails when any diagnostic has severity <see cref="Diagnostics.DiagnosticSeverity.Error"/>.
    /// By default, problems are reported as diagnostics and the set is still returned.
    /// </summary>
    /// <remarks>
    /// A value outside the schema's restrictions (range, length, pattern, number of child elements) is an error, so a
    /// file that is readable but not valid by its schema fails to load with this setting. Loading does not check the
    /// content against the file's version: an element, attribute or value the version does not define (ISOX1006,
    /// ISOX1009) is reported only when the set is saved or validated.
    /// </remarks>
    public bool Strict { get; init; }

    /// <summary>
    /// Whether to copy all other files of the set into memory while loading, so that the set no longer
    /// depends on its source. By default, TimeLogs and other files are read from the source when they are
    /// needed, so the source must stay available as long as the set is used.
    /// </summary>
    public bool Detach { get; init; }

    /// <summary>
    /// The maximum size of a single XML file of the task data (<c>TASKDATA.XML</c>, its external files and
    /// <c>LINKLIST.XML</c>) in bytes. The default is 512 MB. A <c>TASKDATA.XML</c> above the limit cannot be loaded.
    /// TimeLog headers count against <see cref="MaxSetSize"/> instead.
    /// </summary>
    public long MaxXmlFileSize { get; init; } = 512L * 1024 * 1024;

    /// <summary>
    /// The maximum number of bytes read from the set's files in one operation: when loading with
    /// <see cref="Detach"/> (including <c>TASKDATA.XML</c>), and when saving the set later (the other files read from
    /// the source only). It also limits a file added from a stream with <see cref="TaskDataSetFiles.SetAsync"/>.
    /// The default is 4 GB. Only bytes actually read count; the sizes a zip or custom source declares are not
    /// trusted, and a file that is longer or shorter than it declares is treated as damaged.
    /// </summary>
    public long MaxSetSize { get; init; } = 4L * 1024 * 1024 * 1024;

    /// <summary>
    /// The encoding of XML files of the task data (<c>TASKDATA.XML</c>, its external files and <c>LINKLIST.XML</c>; not
    /// TimeLog headers) that are not valid UTF-8 although they state no encoding or claim UTF-8, e.g. files from a
    /// terminal known to write Windows-1250. Files that are valid UTF-8, or that declare another supported encoding,
    /// are read as usual; a file that declares exactly this encoding is read with it even if the library does not
    /// support that code page itself. By default, files that are not valid UTF-8 are read as UTF-8 with each invalid
    /// place replaced by U+FFFD, and an error is reported.
    /// </summary>
    /// <remarks>
    /// On .NET (not .NET Framework), code pages other than Latin-1 are available only after registering
    /// the provider once: <c>Encoding.RegisterProvider(CodePagesEncodingProvider.Instance)</c>; then
    /// <c>Encoding.GetEncoding(1250)</c> works.
    /// </remarks>
    public System.Text.Encoding? Encoding { get; init; }
}

/// <summary>Options for saving a task data set with <c>TaskDataSet.SaveAsync</c>.</summary>
public sealed record SaveOptions
{
    /// <summary>The default options.</summary>
    public static SaveOptions Default { get; } = new();

    /// <summary>
    /// Whether XML files are written in canonical element order and standard formatting. By default, a
    /// loaded set is written as it was read, except for whitespace and attribute order, and values that
    /// were changed are written in the standard format.
    /// </summary>
    public bool Normalize { get; init; }

    /// <summary>Whether attributes and elements that the standard does not define are left out.</summary>
    public bool DropUnknownContent { get; init; }

    /// <summary>
    /// How elements placed in external files (see <see cref="TaskDataSet.GetExternalFile"/>) are saved: each in its
    /// file (the default), or all in <c>TASKDATA.XML</c>. Saving as a single XML file always merges them. The set keeps
    /// the placement either way.
    /// </summary>
    public ExternalFilesMode ExternalFiles { get; init; }

    /// <summary>
    /// Whether existing task data is replaced when saving to a path. A zip or XML file is replaced as a whole. In a
    /// folder, the task data set is replaced, not the folder: the folder must contain a <c>TASKDATA.XML</c>, so that
    /// a wrong path cannot touch unrelated files; ISOXML files (short names ending in <c>.XML</c> or <c>.BIN</c>) that
    /// the new set does not contain are removed, and other files and subfolders are left alone. An empty folder is
    /// used without this setting, and so is the folder, <c>TASKDATA.XML</c> or zip file the set was loaded from, which
    /// a save updates without losing anything.
    /// Saving to a stream or to a target object ignores this setting; the built-in targets take their own
    /// <c>overwrite</c> parameter.
    /// </summary>
    public bool Overwrite { get; init; }

    /// <summary>
    /// Whether saving fails, without writing anything, when any diagnostic has severity
    /// <see cref="Diagnostics.DiagnosticSeverity.Error"/>.
    /// </summary>
    /// <remarks>
    /// Losing data is an error, so a set with a file that is left out (an unavailable file, or the other files of a
    /// single-XML save) cannot be saved with this setting, except over its own source, where such files are kept. To
    /// accept a known loss, save without this setting and check <see cref="IsoXmlResult.Diagnostics"/> yourself. A
    /// value outside the schema's restrictions (range, length, pattern, number of child elements) is an error too, and
    /// so is a reference that names no element, an element of another type or one outside the set, an ID used twice, a
    /// value that loading could not read and kept as written (ISOX1001), and an external file reference with an invalid
    /// name (ISOX5018); also when they were loaded from a file. To save a set with such a reference, remove its file
    /// with <see cref="TaskDataSet.RemoveExternalFile"/> where it is named AFE or TCC and five digits, or save with
    /// <see cref="ExternalFilesMode.Merge"/> or as a single XML file, which leave the reference out. To see them
    /// without saving, call <see cref="TaskDataSet.ValidateAsync"/>, which also checks what the elements mean and the
    /// content of binary point files.
    /// </remarks>
    public bool Strict { get; init; }
}

/// <summary>Options for converting a task data set to another version with <c>TaskDataSet.ConvertAsync</c>.</summary>
public sealed record ConversionOptions
{
    /// <summary>The default options.</summary>
    public static ConversionOptions Default { get; } = new();

    /// <summary>
    /// Whether to refuse a conversion that loses content: one that removes or changes anything
    /// (<see cref="Diagnostics.DiagnosticSeverity.Warning"/>), not only one that cannot be done
    /// (<see cref="Diagnostics.DiagnosticSeverity.Error"/>). It then throws <see cref="IsoXmlDiagnosticsException"/> with
    /// all diagnostics, and nothing changes.
    /// </summary>
    public bool Strict { get; init; }
}

/// <summary>Options for checking a task data set with <c>TaskDataSet.ValidateAsync</c>.</summary>
public sealed record ValidationOptions
{
    /// <summary>The default options.</summary>
    public static ValidationOptions Default { get; } = new();

    /// <summary>
    /// Whether to check the set as a save with <see cref="SaveOptions.Normalize"/> writes it: IDs and references count
    /// in their canonical spelling, so <c>CTR1</c> and <c>CTR01</c> are one ID used twice. By default, they count as
    /// they were read.
    /// </summary>
    public bool Normalize { get; init; }
}

/// <summary>How elements placed in external files are saved (<see cref="SaveOptions.ExternalFiles"/>).</summary>
public enum ExternalFilesMode
{
    /// <summary>
    /// Each element is written to the external file it is placed in, referenced from <c>TASKDATA.XML</c>; an external
    /// file that holds no elements any more is left out, together with its reference.
    /// </summary>
    Preserve,

    /// <summary>All elements are written to <c>TASKDATA.XML</c>, without external files.</summary>
    Merge,
}