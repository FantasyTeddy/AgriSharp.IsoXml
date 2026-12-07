using System;
using System.IO;
using System.Runtime.InteropServices;

namespace AgriSharp.IsoXml.Tests;

/// <summary>What the file system the tests run on does, for tests of behaviour that depends on it.</summary>
internal static class FileSystemTraits
{
    private static readonly Lazy<bool> CaseInsensitive = new(() =>
    {
        var name = "isoxml-case-" + Guid.NewGuid().ToString("N");
        var probe = Path.Combine(Path.GetTempPath(), name + ".TMP");
        File.WriteAllBytes(probe, []);
        try
        {
            return File.Exists(Path.Combine(Path.GetTempPath(), name + ".tmp"));
        }
        finally
        {
            File.Delete(probe);
        }
    });

    /// <summary>Whether a path finds a file whose name differs only in case, as on Windows and usually macOS.</summary>
    public static bool IgnoresCase => CaseInsensitive.Value;

    /// <summary>Whether a file opened for reading cannot be replaced, as on Windows.</summary>
    public static bool LocksOpenFiles => RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
}
