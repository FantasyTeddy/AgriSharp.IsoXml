namespace AgriSharp.IsoXml.Diagnostics;

/// <summary>
/// How to resolve a reference to a file the set does not contain: an argument of
/// <see cref="IsoXmlDiagnostics.ReferencedFileMissing"/>. The English message states it in the words given here.
/// </summary>
/// <remarks>
/// <para>
/// Its values are part of that diagnostic's contract, including the argument positions their words refer to;
/// a value keeps its number.
/// </para>
/// </remarks>
public enum MissingFileRemedy
{
    /// <summary>"add the file with TaskDataSet.Files.Set, or remove the {0}": {0} the element that references it.</summary>
    AddOrRemove = 0,

    /// <summary>"'{1}' cannot be the name of a file of the set: {3}": {1} the name, {3} why, as text.</summary>
    InvalidName = 1,
}
