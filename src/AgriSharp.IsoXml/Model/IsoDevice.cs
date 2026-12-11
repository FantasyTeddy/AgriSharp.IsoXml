using AgriSharp.IsoXml.Devices;
using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>
/// A device (<c>DVC</c>): the description of a machine or implement, with its elements, process data, properties and
/// value presentations.
/// </summary>
/// <remarks>
/// The children refer to each other by object ID (<c>DeviceElementObjectId</c> and the like); see
/// <see cref="GetElementTree"/> for how they link up. The schema requires at least one device element.
/// </remarks>
[IsoElement("DVC")]
public sealed partial class IsoDevice : IsoElement, IIsoIdentifiable, IIsoDesignated
{
    /// <summary>The ID. ISO: DVC.A <c>DeviceId</c>.</summary>
    [IsoAttr("A", Required = true)]
    public partial IsoId? Id { get; set; }

    /// <summary>The name of the device. ISO: DVC.B <c>DeviceDesignator</c>.</summary>
    [IsoAttr("B", MaxLength = 32)]
    public partial string? Designator { get; set; }

    /// <summary>The software version of the device. ISO: DVC.C <c>DeviceSoftwareVersion</c>.</summary>
    [IsoAttr("C", MaxLength = 32)]
    public partial string? SoftwareVersion { get; set; }

    /// <summary>
    /// The NAME of the device's control function. ISO: DVC.D <c>ClientNAME</c> (version 3: <c>WorkingSetMasterNAME</c>).
    /// </summary>
    [IsoAttr("D", Required = true)]
    public partial IsoName ClientName { get; set; }

    /// <summary>The serial number of the device. ISO: DVC.E <c>DeviceSerialNumber</c>.</summary>
    [IsoAttr("E", MaxLength = 32)]
    public partial string? SerialNumber { get; set; }

    /// <summary>
    /// The structure label of the device description. ISO: DVC.F <c>DeviceStructureLabel</c>; 7 to 39 bytes, in version 3
    /// exactly 7.
    /// </summary>
    [IsoAttr("F", Required = true)]
    public partial IsoStructureLabel StructureLabel { get; set; }

    /// <summary>The localization label of the device description. ISO: DVC.G <c>DeviceLocalizationLabel</c>.</summary>
    [IsoAttr("G", Required = true)]
    public partial IsoLocalizationLabel LocalizationLabel { get; set; }

    /// <summary>The device elements (<c>DET</c>); the schema requires at least one.</summary>
    [IsoChild]
    public partial IsoList<IsoDeviceElement> Elements { get; }

    /// <summary>The device properties (<c>DPT</c>).</summary>
    [IsoChild]
    public partial IsoList<IsoDeviceProperty> Properties { get; }

    /// <summary>The device process data (<c>DPD</c>).</summary>
    [IsoChild]
    public partial IsoList<IsoDeviceProcessData> ProcessData { get; }

    /// <summary>The device value presentations (<c>DVP</c>).</summary>
    [IsoChild]
    public partial IsoList<IsoDeviceValuePresentation> ValuePresentations { get; }

    /// <summary>
    /// Builds the tree of the device's elements: each element with its parent and children, and the process data and
    /// properties it references, each with its value presentation. Broken links are listed in
    /// <see cref="DeviceElementTree.Diagnostics"/>; loading, validation and saving report them too, located in the set's
    /// files.
    /// </summary>
    /// <returns>A snapshot of the device; build it again after changing the device.</returns>
    public DeviceElementTree GetElementTree() => DeviceElementTreeBuilder.Build(this);
}
