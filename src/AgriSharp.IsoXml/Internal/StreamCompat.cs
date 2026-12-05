#if NET
using System;
#endif
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace AgriSharp.IsoXml.Internal;

/// <summary>Stream members that differ between .NET and netstandard2.0.</summary>
internal static class StreamCompat
{
#if !NET
    /// <summary>Disposes the stream; netstandard2.0 streams have no asynchronous disposal.</summary>
    public static ValueTask DisposeAsync(this Stream stream)
    {
        stream.Dispose();
        return default;
    }
#endif

    /// <summary>Reads into a part of an array, using the memory-based overload where it exists.</summary>
    public static ValueTask<int> ReadChunkAsync(this Stream stream, byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
#if NET
        return stream.ReadAsync(buffer.AsMemory(offset, count), cancellationToken);
#else
        return new ValueTask<int>(stream.ReadAsync(buffer, offset, count, cancellationToken));
#endif
    }

    /// <summary>Writes a part of an array, using the memory-based overload where it exists.</summary>
    public static ValueTask WriteChunkAsync(this Stream stream, byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
#if NET
        return stream.WriteAsync(buffer.AsMemory(offset, count), cancellationToken);
#else
        return new ValueTask(stream.WriteAsync(buffer, offset, count, cancellationToken));
#endif
    }
}
