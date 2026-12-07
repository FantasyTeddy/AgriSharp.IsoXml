using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>
/// The root element of the link list file <c>LINKLIST.XML</c> (<c>ISO11783LinkList</c>, version 4): groups of links
/// that give elements of the task data further identifiers, such as UUIDs.
/// </summary>
[IsoElement(XmlName, Since = IsoVersion.V4)]
public sealed partial class IsoLinkList : IsoElement
{
    internal const string XmlName = "ISO11783LinkList";

    /// <summary>The major version of the format; the schema allows only 4. XSD: <c>VersionMajor</c>.</summary>
    [IsoAttr("VersionMajor", Required = true)]
    public partial IsoVersion VersionMajor { get; set; }

    /// <summary>The minor version of the format, 0 to 3. XSD: <c>VersionMinor</c>.</summary>
    [IsoAttr("VersionMinor", Required = true)]
    public partial byte VersionMinor { get; set; }

    /// <summary>The manufacturer of the farm management software. XSD: <c>ManagementSoftwareManufacturer</c>.</summary>
    [IsoAttr("ManagementSoftwareManufacturer", Required = true, MaxLength = 32)]
    public partial string ManagementSoftwareManufacturer { get; set; }

    /// <summary>The version of the farm management software. XSD: <c>ManagementSoftwareVersion</c>.</summary>
    [IsoAttr("ManagementSoftwareVersion", Required = true, MaxLength = 32)]
    public partial string ManagementSoftwareVersion { get; set; }

    /// <summary>The manufacturer of the task controller. XSD: <c>TaskControllerManufacturer</c>.</summary>
    [IsoAttr("TaskControllerManufacturer", MaxLength = 32)]
    public partial string? TaskControllerManufacturer { get; set; }

    /// <summary>The version of the task controller. XSD: <c>TaskControllerVersion</c>.</summary>
    [IsoAttr("TaskControllerVersion", MaxLength = 32)]
    public partial string? TaskControllerVersion { get; set; }

    /// <summary>The version of the file. XSD: <c>FileVersion</c>.</summary>
    [IsoAttr("FileVersion", MaxLength = 32)]
    public partial string? FileVersion { get; set; }

    /// <summary>Which kind of system created the file. XSD: <c>DataTransferOrigin</c>.</summary>
    [IsoAttr("DataTransferOrigin", Required = true)]
    public partial IsoDataTransferOrigin DataTransferOrigin { get; set; }

    /// <summary>The link groups (<c>LGP</c>).</summary>
    [IsoChild]
    public partial IsoList<IsoLinkGroup> Groups { get; }
}
