using System;
using AgriSharp.IsoXml.Diagnostics;

namespace AgriSharp.IsoXml;

/// <summary>
/// Thrown when a file cannot be read at all, e.g. because it is not well-formed XML or is not
/// an ISOXML task data file. Problems that still allow a usable result are reported as diagnostics instead.
/// </summary>
public sealed class IsoXmlFormatException : Exception
{
    /// <summary>Creates the exception.</summary>
    public IsoXmlFormatException()
    {
    }

    /// <summary>Creates the exception with a message.</summary>
    public IsoXmlFormatException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception with a message and an inner exception.</summary>
    public IsoXmlFormatException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Creates the exception with a message and the location of the problem.</summary>
    public IsoXmlFormatException(string message, DiagnosticLocation location, Exception? innerException = null)
        : base(message, innerException)
    {
        Location = location;
    }

    /// <summary>Where the problem was found, if known.</summary>
    public DiagnosticLocation? Location { get; }
}
