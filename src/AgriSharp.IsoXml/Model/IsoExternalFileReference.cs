using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>
/// A reference to an external file that holds top-level elements of the set (<c>XFR</c>). Not part of the public
/// model: the set reads the file into <see cref="TaskDataSet.TaskData"/> and writes the references from where its
/// elements are placed.
/// </summary>
[IsoElement("XFR")]
internal sealed partial class IsoExternalFileReference : IsoElement
{
    /// <summary>The file name without extension, e.g. <c>TSK00001</c>. ISO: XFR.A <c>Filename</c>.</summary>
    [IsoAttr("A", Required = true, MaxLength = 8)]
    public partial string FileName { get; set; }

    /// <summary>The file type; 1 (XML) is the only one. ISO: XFR.B <c>Filetype</c>.</summary>
    [IsoAttr("B", Required = true)]
    public partial byte FileType { get; set; }
}

/// <summary>
/// The root element of an external file (<c>XFC</c>). Its elements are moved into <see cref="IsoTaskData"/> when the
/// set is loaded; it keeps their order and the unknown elements of the file for writing it again.
/// </summary>
[IsoElement(XmlName)]
internal sealed partial class IsoExternalFileContents : IsoElement
{
    internal const string XmlName = "XFC";

    /// <summary>The attached files (<c>AFE</c>, version 4).</summary>
    [IsoChild]
    internal partial IsoList<IsoAttachedFile> AttachedFiles { get; }

    /// <summary>The customers (<c>CTR</c>).</summary>
    [IsoChild]
    internal partial IsoList<IsoCustomer> Customers { get; }

    /// <summary>The farms (<c>FRM</c>).</summary>
    [IsoChild]
    internal partial IsoList<IsoFarm> Farms { get; }

    /// <summary>The tasks (<c>TSK</c>).</summary>
    [IsoChild]
    internal partial IsoList<IsoTask> Tasks { get; }
}
