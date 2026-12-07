using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>
/// The root element of a task data file (<c>ISO11783_TaskData</c>).
/// </summary>
[IsoElement(XmlName)]
public sealed partial class IsoTaskData : IsoElement
{
    internal const string XmlName = "ISO11783_TaskData";

    /// <summary>The major version of the format. XSD: <c>VersionMajor</c>.</summary>
    [IsoAttr("VersionMajor", Required = true)]
    public partial IsoVersion VersionMajor { get; set; }

    /// <summary>The minor version of the format. XSD: <c>VersionMinor</c>.</summary>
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

    /// <summary>Which kind of system created the file. XSD: <c>DataTransferOrigin</c>.</summary>
    [IsoAttr("DataTransferOrigin", Required = true)]
    public partial IsoDataTransferOrigin DataTransferOrigin { get; set; }

    /// <summary>The language of the texts in the file, e.g. <c>en</c>. XSD: <c>lang</c> (version 4 only).</summary>
    [IsoAttr("lang", Since = IsoVersion.V4, MaxLength = 32)]
    public partial string? Language { get; set; }

    /// <summary>The attached files (<c>AFE</c>, version 4).</summary>
    [IsoChild]
    public partial IsoList<IsoAttachedFile> AttachedFiles { get; }

    /// <summary>The base stations (<c>BSN</c>, version 4).</summary>
    [IsoChild]
    public partial IsoList<IsoBaseStation> BaseStations { get; }

    /// <summary>The groups of coded comments (<c>CCG</c>).</summary>
    [IsoChild]
    public partial IsoList<IsoCodedCommentGroup> CodedCommentGroups { get; }

    /// <summary>The coded comments (<c>CCT</c>).</summary>
    [IsoChild]
    public partial IsoList<IsoCodedComment> CodedComments { get; }

    /// <summary>The colour legends (<c>CLD</c>).</summary>
    [IsoChild]
    public partial IsoList<IsoColourLegend> ColourLegends { get; }

    /// <summary>The cultural practices (<c>CPC</c>).</summary>
    [IsoChild]
    public partial IsoList<IsoCulturalPractice> CulturalPractices { get; }

    /// <summary>The crop types (<c>CTP</c>) with their varieties.</summary>
    [IsoChild]
    public partial IsoList<IsoCropType> CropTypes { get; }

    /// <summary>The customers (<c>CTR</c>).</summary>
    [IsoChild]
    public partial IsoList<IsoCustomer> Customers { get; }

    /// <summary>The devices (<c>DVC</c>).</summary>
    [IsoChild]
    public partial IsoList<IsoDevice> Devices { get; }

    /// <summary>The farms (<c>FRM</c>).</summary>
    [IsoChild]
    public partial IsoList<IsoFarm> Farms { get; }

    /// <summary>The operation techniques (<c>OTQ</c>).</summary>
    [IsoChild]
    public partial IsoList<IsoOperationTechnique> OperationTechniques { get; }

    /// <summary>The products (<c>PDT</c>).</summary>
    [IsoChild]
    public partial IsoList<IsoProduct> Products { get; }

    /// <summary>The partfields (<c>PFD</c>): the fields with their shapes.</summary>
    [IsoChild]
    public partial IsoList<IsoPartfield> Partfields { get; }

    /// <summary>The product groups (<c>PGP</c>).</summary>
    [IsoChild]
    public partial IsoList<IsoProductGroup> ProductGroups { get; }

    /// <summary>The capabilities of task controllers (<c>TCC</c>, version 4).</summary>
    [IsoChild]
    public partial IsoList<IsoTaskControllerCapabilities> TaskControllerCapabilities { get; }

    /// <summary>The tasks (<c>TSK</c>).</summary>
    [IsoChild]
    public partial IsoList<IsoTask> Tasks { get; }

    /// <summary>The value presentations (<c>VPN</c>).</summary>
    [IsoChild]
    public partial IsoList<IsoValuePresentation> ValuePresentations { get; }

    /// <summary>The workers (<c>WKR</c>).</summary>
    [IsoChild]
    public partial IsoList<IsoWorker> Workers { get; }

    /// <summary>The references to external files (<c>XFR</c>), managed by the set.</summary>
    [IsoChild]
    internal partial IsoList<IsoExternalFileReference> ExternalFileReferences { get; }
}

/// <summary>Which kind of system created a task data file (<c>DataTransferOrigin</c>).</summary>
public enum IsoDataTransferOrigin : byte
{
    /// <summary>A farm management information system.</summary>
    Fmis = 1,

    /// <summary>A mobile implement control system (task controller).</summary>
    Mics = 2,
}
