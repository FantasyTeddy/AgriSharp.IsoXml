using System.Collections.Generic;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Internal;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.TimeLogs;

/// <summary>
/// The header of one TimeLog, read with <see cref="TaskDataSet.ReadTimeLogHeadersAsync"/>, or why it could not be read.
/// </summary>
public sealed class TimeLogHeaderResult : IsoXmlResult
{
    internal TimeLogHeaderResult(IsoTimeLog timeLog, TimeLogHeader? header, IReadOnlyList<Diagnostic> diagnostics)
        : base(diagnostics)
    {
        Guard.NotNull(timeLog);
        TimeLog = timeLog;
        Header = header;
    }

    /// <summary>The TimeLog whose header this is.</summary>
    public IsoTimeLog TimeLog { get; }

    /// <summary>
    /// The header: what each record holds, such as the device elements whose values are logged; or
    /// <see langword="null"/> if it could not be read, and <see cref="IsoXmlResult.Diagnostics"/> says why.
    /// </summary>
    public TimeLogHeader? Header { get; }

    /// <summary>
    /// Throws an <see cref="IsoXmlDiagnosticsException"/> if a diagnostic is an error; returns this result otherwise.
    /// </summary>
    /// <returns>This result.</returns>
    /// <exception cref="IsoXmlDiagnosticsException">A diagnostic is an error.</exception>
    public TimeLogHeaderResult ThrowIfErrors()
    {
        ThrowIfErrorsCore("Reading the header of the TimeLog '" + TimeLog.FileName + "'");
        return this;
    }
}
