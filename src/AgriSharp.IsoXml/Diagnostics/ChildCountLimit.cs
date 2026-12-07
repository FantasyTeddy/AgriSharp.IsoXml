namespace AgriSharp.IsoXml.Diagnostics;

/// <summary>
/// The limit a number of child elements breaks: an argument of <see cref="IsoXmlDiagnostics.ChildCount"/>. The English
/// message states it in the words given here, where <c>{5}</c> is the limit.
/// </summary>
/// <remarks>
/// <para>
/// Its values are part of that diagnostic's contract, including the argument positions their words refer to;
/// a value keeps its number.
/// </para>
/// </remarks>
public enum ChildCountLimit
{
    /// <summary>"at least {5}".</summary>
    AtLeast = 0,

    /// <summary>"at most {5}".</summary>
    AtMost = 1,
}
