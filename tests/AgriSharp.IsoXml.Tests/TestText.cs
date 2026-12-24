using System.Text;

namespace AgriSharp.IsoXml.Tests;

/// <summary>Text edits for test input that work on every target framework.</summary>
internal static class TestText
{
    /// <summary>Replaces text pairwise: old, new, old, new, and so on.</summary>
    public static string With(this string text, params string[] pairs)
    {
        var result = new StringBuilder(text);
        for (var i = 0; i < pairs.Length; i += 2)
        {
            result.Replace(pairs[i], pairs[i + 1]);
        }

        return result.ToString();
    }

    /// <summary>Elements the standard does not define, nested the given number of levels deep.</summary>
    public static string Nested(int levels) =>
        new StringBuilder().Insert(0, "<X>", levels).Insert(3 * levels, "</X>", levels).ToString();
}
