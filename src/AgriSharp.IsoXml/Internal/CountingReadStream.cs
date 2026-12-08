using System;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace AgriSharp.IsoXml.Internal;

/// <summary>
/// The number of bytes one operation (a load with Detach, or a save) may still read from other files.
/// Shared by all files of the operation.
/// </summary>
internal sealed class SizeBudget(long remaining, string limitName)
{
    private readonly long _limit = remaining;

    public long Remaining { get; private set; } = remaining;

    /// <summary>Gives back what a file consumed whose content was discarded, e.g. because it was rejected.</summary>
    public void Restore(long remaining) => Remaining = remaining;

    public void Consume(int count, string fileName)
    {
        Remaining -= count;
        if (Remaining < 0)
        {
            throw new IsoXmlLimitExceededException(
                $"Reading '{fileName}' exceeds the limit for the whole set ({limitName}).", limitName, _limit);
        }
    }
}

/// <summary>
/// Wraps a source stream and counts the bytes actually read. Sizes that files declare (e.g. zip entries) are
/// not trusted: reading fails as soon as a file is longer than it declared, longer than a limit, or exhausts the
/// shared budget, and at the end if it was shorter than it declared.
/// </summary>
internal sealed class CountingReadStream : Stream
{
    /// <summary>The largest byte array .NET can allocate.</summary>
    public const long MaxArrayLength = 0x7FFFFFC7;

    private readonly Stream _inner;
    private readonly string _name;
    private readonly string _subject;
    private readonly long? _declaredLength;
    private readonly long _maxLength;
    private readonly string _maxLengthName;
    private readonly SizeBudget? _budget;
    private long _count;

    /// <param name="inner">The stream to read; it is disposed with this stream.</param>
    /// <param name="name">The file name used in messages, or <see langword="null"/> for data that is not a file of the set, such as a stream being read into memory.</param>
    /// <param name="declaredLength">The length the file declares, or <see langword="null"/> if unknown.</param>
    /// <param name="maxLength">The limit for this file alone.</param>
    /// <param name="maxLengthName">How the limit is named in messages, e.g. <c>LoadOptions.MaxXmlFileSize</c>.</param>
    /// <param name="budget">The budget shared with other files, if any.</param>
    public CountingReadStream(Stream inner, string? name, long? declaredLength, long maxLength, string maxLengthName, SizeBudget? budget)
    {
        _inner = inner;
        _name = name ?? "data";
        _subject = name is null ? "The data" : "'" + name + "'";
        _declaredLength = declaredLength;
        _maxLength = maxLength;
        _maxLengthName = maxLengthName;
        _budget = budget;
    }

    /// <summary>The limit for a file that is read into memory: the given limit, but at most what fits in an array.</summary>
    public static (long Max, string Name) InMemoryLimit(long limit, string limitName) =>
        limit <= MaxArrayLength ? (limit, limitName) : (MaxArrayLength, "2 GB, the most that fits in memory");

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => _count;
        set => throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        try
        {
            return Count(_inner.Read(buffer, offset, count), count);
        }
        catch (InvalidDataException ex)
        {
            throw Damaged(ex);
        }
    }

    public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        try
        {
            return Count(await _inner.ReadChunkAsync(buffer, offset, count, cancellationToken).ConfigureAwait(false), count);
        }
        catch (InvalidDataException ex)
        {
            throw Damaged(ex);
        }
    }

#if NET
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        try
        {
            return Count(await _inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false), buffer.Length);
        }
        catch (InvalidDataException ex)
        {
            throw Damaged(ex);
        }
    }
#endif

    public override void Flush()
    {
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _inner.Dispose();
        }

        base.Dispose(disposing);
    }

    private int Count(int read, int requested)
    {
        if (read == 0)
        {
            if (requested > 0 && _declaredLength is { } declared && _count < declared)
            {
                throw new IsoXmlFormatException(
                    $"{_subject} is shorter than it declares ({Format(_count)} of {Format(declared)} bytes); it is damaged.");
            }

            return 0;
        }

        _count += read;
        if (_declaredLength is { } length && _count > length)
        {
            throw new IsoXmlFormatException(
                $"{_subject} is longer than the {Format(length)} bytes it declares; it is damaged or manipulated.");
        }

        if (_count > _maxLength)
        {
            throw new IsoXmlLimitExceededException(
                $"{_subject} is larger than the limit of {Format(_maxLength)} bytes ({_maxLengthName}).", _maxLengthName, _maxLength);
        }

        _budget?.Consume(read, _name);
        return read;
    }

    /// <summary>
    /// Data that cannot be decompressed is reported like any other damaged file. Since .NET 11 this includes a zip
    /// entry whose size or checksum does not match its data, which .NET then finds before this stream does.
    /// </summary>
    private IsoXmlFormatException Damaged(InvalidDataException ex) =>
        new($"{_subject} is damaged: its data cannot be decompressed, or does not match its stated size or checksum.", ex);

    private static string Format(long value) => value.ToString("N0", CultureInfo.InvariantCulture);
}
