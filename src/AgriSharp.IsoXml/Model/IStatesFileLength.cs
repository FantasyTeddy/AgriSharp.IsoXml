namespace AgriSharp.IsoXml.Model;

/// <summary>An element that references a file and may state its length.</summary>
internal interface IStatesFileLength
{
    /// <summary>The stated length of the referenced file in bytes, or <see langword="null"/> if none is stated.</summary>
    uint? FileLength { get; set; }
}