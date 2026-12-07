using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>
/// A TimeLog of a task (<c>TLG</c>): the values a task controller logged while the task ran. It references two files of
/// the set, the header <c>TLGnnnnn.XML</c> and the binary data <c>TLGnnnnn.BIN</c>, which are in
/// <see cref="TaskDataSet.Files"/>.
/// </summary>
[IsoElement("TLG")]
public sealed partial class IsoTimeLog : IsoElement, IStatesFileLength
{
    /// <summary>
    /// The name of the TimeLog's files without extension, e.g. <c>TLG00001</c> for <c>TLG00001.XML</c> and
    /// <c>TLG00001.BIN</c>. ISO: TLG.A <c>Filename</c>.
    /// </summary>
    [IsoAttr("A", Required = true, MaxLength = 8, Pattern = "TLG[0-9][0-9][0-9][0-9][0-9]", CollapseWhiteSpace = true)]
    public partial string FileName { get; set; }

    /// <summary>
    /// The length of the binary file <c>TLGnnnnn.BIN</c> in bytes. Saving sets it to the file's actual length if it is
    /// present. ISO: TLG.B <c>Filelength</c>.
    /// </summary>
    [IsoAttr("B", Min = 0, Max = 4294967294)]
    public partial uint? FileLength { get; set; }

    /// <summary>The format of the binary file. ISO: TLG.C <c>TimeLogType</c>.</summary>
    [IsoAttr("C", Required = true)]
    public partial IsoTimeLogType Type { get; set; }
}

/// <summary>The format of a TimeLog's binary file (TLG.C <c>TimeLogType</c>).</summary>
public enum IsoTimeLogType : byte
{
    /// <summary>Binary TimeLog file type 1.</summary>
    Binary = 1,
}
