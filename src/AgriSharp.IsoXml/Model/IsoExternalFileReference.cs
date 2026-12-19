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
/// <remarks>
/// It also holds the two elements <c>TASKDATA.XML</c> can hold and an external file cannot (<c>AFE</c>, <c>TCC</c>),
/// both of them in a file named <c>AFE</c> or <c>TCC</c> and five digits; in any other file they stay unknown
/// elements.
/// </remarks>
[IsoElement(XmlName)]
internal sealed partial class IsoExternalFileContents : IsoElement
{
    internal const string XmlName = "XFC";

    /// <summary>
    /// The attached files (<c>AFE</c>), read only from a file named <c>AFE</c> or <c>TCC</c> and five digits, which
    /// the schema does not allow; real sets hold such files.
    /// </summary>
    [IsoChild]
    internal partial IsoList<IsoAttachedFile> AttachedFiles { get; }

    /// <summary>The base stations (<c>BSN</c>).</summary>
    [IsoChild]
    internal partial IsoList<IsoBaseStation> BaseStations { get; }

    /// <summary>The groups of coded comments (<c>CCG</c>).</summary>
    [IsoChild]
    internal partial IsoList<IsoCodedCommentGroup> CodedCommentGroups { get; }

    /// <summary>The coded comments (<c>CCT</c>).</summary>
    [IsoChild]
    internal partial IsoList<IsoCodedComment> CodedComments { get; }

    /// <summary>The colour legends (<c>CLD</c>).</summary>
    [IsoChild]
    internal partial IsoList<IsoColourLegend> ColourLegends { get; }

    /// <summary>The cultural practices (<c>CPC</c>).</summary>
    [IsoChild]
    internal partial IsoList<IsoCulturalPractice> CulturalPractices { get; }

    /// <summary>The crop types (<c>CTP</c>).</summary>
    [IsoChild]
    internal partial IsoList<IsoCropType> CropTypes { get; }

    /// <summary>The customers (<c>CTR</c>).</summary>
    [IsoChild]
    internal partial IsoList<IsoCustomer> Customers { get; }

    /// <summary>The devices (<c>DVC</c>).</summary>
    [IsoChild]
    internal partial IsoList<IsoDevice> Devices { get; }

    /// <summary>The farms (<c>FRM</c>).</summary>
    [IsoChild]
    internal partial IsoList<IsoFarm> Farms { get; }

    /// <summary>The operation techniques (<c>OTQ</c>).</summary>
    [IsoChild]
    internal partial IsoList<IsoOperationTechnique> OperationTechniques { get; }

    /// <summary>The products (<c>PDT</c>).</summary>
    [IsoChild]
    internal partial IsoList<IsoProduct> Products { get; }

    /// <summary>The partfields (<c>PFD</c>).</summary>
    [IsoChild]
    internal partial IsoList<IsoPartfield> Partfields { get; }

    /// <summary>The product groups (<c>PGP</c>).</summary>
    [IsoChild]
    internal partial IsoList<IsoProductGroup> ProductGroups { get; }

    /// <summary>
    /// The task controller capabilities (<c>TCC</c>), read only from a file named <c>AFE</c> or <c>TCC</c> and five
    /// digits, which the schema does not allow; real exports hold such files.
    /// </summary>
    [IsoChild]
    internal partial IsoList<IsoTaskControllerCapabilities> TaskControllerCapabilities { get; }

    /// <summary>The tasks (<c>TSK</c>).</summary>
    [IsoChild]
    internal partial IsoList<IsoTask> Tasks { get; }

    /// <summary>The value presentations (<c>VPN</c>).</summary>
    [IsoChild]
    internal partial IsoList<IsoValuePresentation> ValuePresentations { get; }

    /// <summary>The workers (<c>WKR</c>).</summary>
    [IsoChild]
    internal partial IsoList<IsoWorker> Workers { get; }
}
