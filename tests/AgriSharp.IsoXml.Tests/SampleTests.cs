#if NET
using System;
using System.IO;
using AgriSharp.IsoXml.Samples;

namespace AgriSharp.IsoXml.Tests;

/// <summary>Runs every sample so that they cannot silently go out of date.</summary>
public class SampleTests
{
    [Fact]
    public void BuildModelInCode_runs()
    {
        using var output = new StringWriter();
        BuildModelInCode.Run(output);
        Assert.Contains("customer Miller, farm Hillside Farm", output.ToString(), StringComparison.Ordinal);
    }
}
#endif
