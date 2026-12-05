using System;

namespace AgriSharp.IsoXml;

/// <summary>
/// The base of the exceptions the library throws when it rejects data or the limits set in the options:
/// <see cref="IsoXmlFormatException"/>, <see cref="IsoXmlLimitExceededException"/> and
/// <see cref="IsoXmlDiagnosticsException"/>. Failures of the file system or a stream are reported with the usual
/// .NET exceptions, such as <see cref="System.IO.IOException"/>, and so are invalid arguments and calls.
/// </summary>
public abstract class IsoXmlException : Exception
{
    /// <summary>Creates the exception.</summary>
    protected IsoXmlException()
    {
    }

    /// <summary>Creates the exception with a message.</summary>
    protected IsoXmlException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception with a message and an inner exception.</summary>
    protected IsoXmlException(string message, Exception? innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// Thrown when reading a set would exceed a limit: a limit set in <see cref="LoadOptions"/>, such as
/// <see cref="LoadOptions.MaxSetSize"/> or <see cref="LoadOptions.MaxXmlFileSize"/>, or the most a single file can
/// hold in memory. The data may be fine; raise the limit to read it.
/// </summary>
public sealed class IsoXmlLimitExceededException : IsoXmlException
{
    /// <summary>Creates the exception.</summary>
    public IsoXmlLimitExceededException()
        : this("A limit was exceeded.")
    {
    }

    /// <summary>Creates the exception with a message.</summary>
    public IsoXmlLimitExceededException(string message)
        : base(message)
    {
        LimitName = string.Empty;
    }

    /// <summary>Creates the exception with a message and an inner exception.</summary>
    public IsoXmlLimitExceededException(string message, Exception innerException)
        : base(message, innerException)
    {
        LimitName = string.Empty;
    }

    /// <summary>Creates the exception with a message and the limit that was exceeded.</summary>
    public IsoXmlLimitExceededException(string message, string limitName, long limit, Exception? innerException = null)
        : base(message, innerException)
    {
        LimitName = limitName;
        Limit = limit;
    }

    /// <summary>
    /// The option that sets the limit, e.g. <c>LoadOptions.MaxSetSize</c>, or a description of a fixed limit;
    /// empty if not known.
    /// </summary>
    public string LimitName { get; }

    /// <summary>The limit in bytes, or 0 if not known.</summary>
    public long Limit { get; }
}
