using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>
/// A file attached to the task data (<c>AFE</c>, version 4), e.g. <c>LINKLIST.XML</c>. The file is in
/// <see cref="TaskDataSet.Files"/>, except the link list, which is <see cref="TaskDataSet.LinkList"/>.
/// </summary>
[IsoElement("AFE", Since = IsoVersion.V4)]
public sealed partial class IsoAttachedFile : IsoElement, IStatesFileLength
{
    /// <summary>The file name with extension, e.g. <c>LINKLIST.XML</c>. ISO: AFE.A <c>FilenameWithExtension</c>.</summary>
    [IsoAttr("A", Required = true, MaxLength = 12, Pattern = "([0-9]|[A-Z]){8}.([0-9]|[A-Z]){3}", CollapseWhiteSpace = true)]
    public partial string FileNameWithExtension { get; set; }

    /// <summary>Whether the task controller keeps the file. ISO: AFE.B <c>Preserve</c>.</summary>
    [IsoAttr("B", Required = true)]
    public partial IsoAttachedFilePreserve Preserve { get; set; }

    /// <summary>
    /// The GS1 Global Location Number of the manufacturer that defines the file type. ISO: AFE.C <c>ManufacturerGLN</c>.
    /// </summary>
    [IsoAttr("C", Required = true, MaxLength = 32)]
    public partial string ManufacturerGln { get; set; }

    /// <summary>The type of the file, defined by the manufacturer. ISO: AFE.D <c>FileType</c>.</summary>
    [IsoAttr("D", Required = true, Min = 1, Max = 254)]
    public partial byte FileType { get; set; }

    /// <summary>The version of the file. ISO: AFE.E <c>FileVersion</c>.</summary>
    [IsoAttr("E", MaxLength = 32)]
    public partial string? FileVersion { get; set; }

    /// <summary>
    /// The length of the file in bytes. Saving sets it to the file's actual length if it is present.
    /// ISO: AFE.F <c>FileLength</c>.
    /// </summary>
    [IsoAttr("F", Min = 0, Max = 4294967294)]
    public partial uint? FileLength { get; set; }
}

/// <summary>Whether a task controller keeps an attached file (AFE.B <c>Preserve</c>).</summary>
public enum IsoAttachedFilePreserve : byte
{
    /// <summary>The task controller does not need to keep the file.</summary>
    NotRequired = 1,

    /// <summary>The task controller keeps the file and sends it back to the farm management system.</summary>
    PreserveAndReturn = 2,
}
