using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace AgriSharp.IsoXml.Tests.RealWorld;

/// <summary>
/// Third-party test files listed in <c>manifest.tsv</c>: downloaded once at a fixed commit, checked by SHA-256 and kept
/// in a cache outside version control (<c>.testfiles</c> at the repository root, or the folder that the environment
/// variable <c>AGRISHARP_TEST_FILES</c> names). They are never committed.
/// </summary>
/// <remarks>
/// When the files can be neither found nor downloaded, the tests that need them are skipped; with the environment
/// variable <c>AGRISHARP_REQUIRE_TEST_FILES=1</c> (for CI) they fail instead. A downloaded file whose size or SHA-256
/// differs from the manifest always fails them. Without the repository (no <c>AgriSharp.IsoXml.slnx</c> above the test
/// output), the cache is <c>AgriSharp.IsoXml</c> in the temporary folder.
/// </remarks>
internal static class TestFiles
{
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);
    private static bool _checked;
    private static Problem? _problem;

    static TestFiles()
    {
        var sources = new Dictionary<string, TestSource>(StringComparer.Ordinal);
        var entries = new List<TestFile>();
        var number = 0;
        foreach (var line in File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "RealWorld", "manifest.tsv")))
        {
            number++;
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            var parts = line.Split('\t');
            if (parts is ["source", var name, var repository, var commit, var license, var root])
            {
                sources.Add(name, new TestSource(name, repository, commit, license, root));
            }
            else if (parts is ["file", var source, var sha256, var size, var path]
                && sources.TryGetValue(source, out var from)
                && long.TryParse(size, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var bytes))
            {
                entries.Add(new TestFile(from, sha256, bytes, path));
            }
            else
            {
                throw new InvalidDataException($"manifest.tsv, line {number}: not a source or file line of a known source.");
            }
        }

        Files = entries;
    }

    /// <summary>All files of the manifest.</summary>
    public static IReadOnlyList<TestFile> Files { get; }

    /// <summary>The cache folder.</summary>
    public static string CacheRoot { get; } = Environment.GetEnvironmentVariable("AGRISHARP_TEST_FILES") is { Length: > 0 } folder
        ? Path.GetFullPath(folder)
        : Path.Combine(RepositoryRoot(), ".testfiles");

    /// <summary>The local path of a file in the cache.</summary>
    public static string LocalPath(TestFile file) =>
        Path.Combine(CacheRoot, file.Source.Name, file.Path.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>Makes sure every file is in the cache, else skips the test (or fails it, when required).</summary>
    public static async Task RequireAsync()
    {
        await Gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (!_checked)
            {
                // A cancelled run throws here and leaves the check for the next test.
                _problem = await EnsureAllAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
                _checked = true;
            }
        }
        finally
        {
            Gate.Release();
        }

        if (_problem is not { } problem)
        {
            return;
        }

        if (problem.Corrupt)
        {
            Assert.Fail($"The third-party test files do not match the manifest: {problem.Message}");
        }

        if (Environment.GetEnvironmentVariable("AGRISHARP_REQUIRE_TEST_FILES") == "1")
        {
            Assert.Fail($"The third-party test files are required but unavailable: {problem.Message}");
        }

        Assert.Skip($"The third-party test files are unavailable (set AGRISHARP_REQUIRE_TEST_FILES=1 to fail instead): {problem.Message}");
    }

    private static async Task<Problem?> EnsureAllAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var http = new HttpClient { Timeout = Timeout };
            foreach (var file in Files)
            {
                await EnsureAsync(http, file, cancellationToken).ConfigureAwait(false);
            }

            return null;
        }
        catch (InvalidDataException e)
        {
            return new Problem(e.Message, Corrupt: true);
        }
        catch (Exception e) when (!cancellationToken.IsCancellationRequested
            && e is HttpRequestException or IOException or TaskCanceledException or UnauthorizedAccessException)
        {
            return new Problem(e.Message, Corrupt: false);
        }
    }

    private static async Task EnsureAsync(HttpClient http, TestFile file, CancellationToken cancellationToken)
    {
        var path = LocalPath(file);
        if (File.Exists(path) && IsIntact(File.ReadAllBytes(path), file))
        {
            return;
        }

        var url = $"https://raw.githubusercontent.com/{file.Source.Repository}/{file.Source.Commit}/"
            + string.Join("/", (file.Source.Root + file.Path).Split('/').Select(Uri.EscapeDataString));
        using var response = await http.GetAsync(new Uri(url), cancellationToken).ConfigureAwait(false);
        _ = response.EnsureSuccessStatusCode();
#if NET
        var content = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
#else
        var content = await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
#endif
        if (!IsIntact(content, file))
        {
            throw new InvalidDataException($"{url} does not have the size and SHA-256 that the manifest lists.");
        }

        // Write to a folder of its own (a set folder loads every file in it) and move into place, so that parallel test
        // runs never see a partial file; an intact file another run put in place meanwhile is kept.
        var downloads = Path.Combine(CacheRoot, ".download");
        Directory.CreateDirectory(downloads);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = Path.Combine(downloads, Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            File.WriteAllBytes(temporary, content);
            if (File.Exists(path) && !IsIntact(File.ReadAllBytes(path), file))
            {
                File.Delete(path);
            }

            File.Move(temporary, path);
        }
        catch (IOException) when (File.Exists(path) && IsIntact(File.ReadAllBytes(path), file))
        {
            // Another test run put the same file in place.
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    private static bool IsIntact(byte[] content, TestFile file)
    {
        if (content.Length != file.Size)
        {
            return false;
        }

#if NET
        var hash = SHA256.HashData(content);
#else
        using var sha = SHA256.Create();
        var hash = sha.ComputeHash(content);
#endif
        return string.Concat(hash.Select(b => b.ToString("x2", System.Globalization.CultureInfo.InvariantCulture))) == file.Sha256;
    }

    private static string RepositoryRoot()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "AgriSharp.IsoXml.slnx")))
            {
                return folder.FullName;
            }
        }

        return Path.Combine(Path.GetTempPath(), "AgriSharp.IsoXml");
    }
}

/// <summary>Why the files are unavailable; corrupt when a download does not match the manifest.</summary>
internal sealed record Problem(string Message, bool Corrupt);

/// <summary>A repository that test files come from.</summary>
internal sealed record TestSource(string Name, string Repository, string Commit, string License, string Root);

/// <summary>A test file: its source, checksum, size and path below the source's root.</summary>
internal sealed record TestFile(TestSource Source, string Sha256, long Size, string Path);
