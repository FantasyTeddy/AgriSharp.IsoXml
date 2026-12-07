namespace AgriSharp.IsoXml.Diagnostics;

/// <summary>
/// What happens to a file that is missing or cannot be read: an argument of
/// <see cref="IsoXmlDiagnostics.ExternalFileMissing"/>, <see cref="IsoXmlDiagnostics.ExternalFileUnreadable"/> and
/// <see cref="IsoXmlDiagnostics.LinkListUnreadable"/>. The English message states it in the words given here.
/// </summary>
/// <remarks>
/// <para>
/// Its values are part of that diagnostic's contract, including the argument positions their words refer to;
/// a value keeps its number.
/// </para>
/// </remarks>
public enum FileOutcome
{
    /// <summary>"kept": the file, or the reference to it, stays in the set as it is (loading, validating, saving).</summary>
    Kept = 0,

    /// <summary>"kept unchanged": saving over the set's own source does not write the file; it stays there as it is.</summary>
    KeptUnchanged = 1,

    /// <summary>"saved unchanged": saving writes the file's content as it was read.</summary>
    SavedUnchanged = 2,

    /// <summary>"left out of this save": the file is not written, and neither is a reference to it.</summary>
    LeftOut = 3,

    /// <summary>"left out of this save with its reference, as it could not be read at all": not even its content as read can be written.</summary>
    LeftOutUnreadable = 4,
}
