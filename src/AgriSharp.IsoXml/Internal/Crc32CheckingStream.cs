using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace AgriSharp.IsoXml.Internal;

/// <summary>
/// Computes the CRC-32 of a zip entry while it is read and compares it with the checksum stored in the archive
/// when the end is reached. This catches damaged entries, and entries that hold more data than they declare,
/// which .NET otherwise cuts off silently at the declared size.
/// </summary>
internal sealed class Crc32CheckingStream(Stream inner, string name, uint expected) : Stream
{
    private static readonly uint[] Table = BuildTable();

    private uint _crc = 0xFFFFFFFF;
    private bool _checked;

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int offset, int count) =>
        Update(buffer, offset, inner.Read(buffer, offset, count), count);

    public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        Update(buffer, offset, await inner.ReadChunkAsync(buffer, offset, count, cancellationToken).ConfigureAwait(false), count);

#if NET
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        var read = await inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
        var span = buffer.Span;
        for (var i = 0; i < read; i++)
        {
            _crc = Table[(_crc ^ span[i]) & 0xFF] ^ (_crc >> 8);
        }

        CheckAtEnd(read, buffer.Length);
        return read;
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
            inner.Dispose();
        }

        base.Dispose(disposing);
    }

    private static uint[] BuildTable()
    {
        var table = new uint[256];
        for (uint i = 0; i < table.Length; i++)
        {
            var value = i;
            for (var bit = 0; bit < 8; bit++)
            {
                value = (value & 1) != 0 ? 0xEDB88320 ^ (value >> 1) : value >> 1;
            }

            table[i] = value;
        }

        return table;
    }

    private int Update(byte[] buffer, int offset, int read, int requested)
    {
        for (var i = 0; i < read; i++)
        {
            _crc = Table[(_crc ^ buffer[offset + i]) & 0xFF] ^ (_crc >> 8);
        }

        CheckAtEnd(read, requested);
        return read;
    }

    private void CheckAtEnd(int read, int requested)
    {
        if (read == 0 && requested > 0 && !_checked)
        {
            _checked = true;
            if ((_crc ^ 0xFFFFFFFF) != expected)
            {
                throw new IsoXmlFormatException(
                    $"'{name}' does not match the checksum stored in the zip archive; it is damaged or holds more data than it declares.");
            }
        }
    }
}
