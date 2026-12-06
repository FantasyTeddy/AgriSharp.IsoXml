using System;
using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>
/// A process data of a device (<c>DPD</c>): a value identified by its DDI.
/// </summary>
[IsoElement("DPD")]
public sealed partial class IsoDeviceProcessData : IsoElement
{
    /// <summary>The object ID within the device, 1 to 65534. ISO: DPD.A <c>DeviceProcessDataObjectId</c>.</summary>
    [IsoAttr("A", Required = true)]
    public partial ushort ObjectId { get; set; }

    /// <summary>The DDI of the value. ISO: DPD.B <c>DeviceProcessDataDDI</c>.</summary>
    [IsoAttr("B", Required = true)]
    public partial IsoDdi Ddi { get; set; }

    /// <summary>
    /// The properties of the value: 0 to 7, in version 3 0 to 3. ISO: DPD.C <c>DeviceProcessDataProperty</c>.
    /// </summary>
    [IsoAttr("C", Required = true)]
    public partial IsoProcessDataProperties Properties { get; set; }

    /// <summary>
    /// The trigger methods of the value, 0 to 31. ISO: DPD.D <c>DeviceProcessDataTriggerMethods</c>.
    /// </summary>
    [IsoAttr("D", Required = true)]
    public partial IsoTriggerMethods TriggerMethods { get; set; }

    /// <summary>The name of the value. ISO: DPD.E <c>DeviceProcessDataDesignator</c>.</summary>
    [IsoAttr("E", MaxLength = 32)]
    public partial string? Designator { get; set; }

    /// <summary>
    /// The object ID of the value presentation (<c>DVP</c>) of the device to show the value with, 1 to 65534.
    /// ISO: DPD.F <c>DeviceValuePresentationObjectId</c>.
    /// </summary>
    [IsoAttr("F")]
    public partial ushort? ValuePresentationObjectId { get; set; }
}

/// <summary>The properties of a device process data (DPD.C <c>DeviceProcessDataProperty</c>), a set of bits.</summary>
/// <remarks>
/// The schema defines only the range, 0 to 7 (version 3: 0 to 3). The meaning of the bits comes from implementations
/// (isoxml-go and the dev4Agriculture library agree); this library has not checked it against ISO 11783-10. Values with
/// other bits are kept and reported when read.
/// </remarks>
[Flags]
public enum IsoProcessDataProperties : byte
{
    /// <summary>No property.</summary>
    None = 0,

    /// <summary>The value belongs to the device's default set of values to log (bit value 1).</summary>
    DefaultSet = 1,

    /// <summary>The value can be set (bit value 2).</summary>
    Settable = 2,

    /// <summary>The device is the control source of the value (bit value 4; version 4).</summary>
    [IsoSince(IsoVersion.V4)]
    ControlSource = 4,
}

/// <summary>
/// How a task controller can have a device process data logged (DPD.D <c>DeviceProcessDataTriggerMethods</c>), a set of
/// bits.
/// </summary>
/// <remarks>
/// The schema defines only the range, 0 to 31. The meaning of the bits comes from implementations (isoxml-go and the
/// dev4Agriculture library agree); this library has not checked it against ISO 11783-10. Values with other bits are kept
/// and reported when read.
/// </remarks>
[Flags]
public enum IsoTriggerMethods : byte
{
    /// <summary>No trigger method.</summary>
    None = 0,

    /// <summary>At a time interval (bit value 1).</summary>
    TimeInterval = 1,

    /// <summary>At a distance interval (bit value 2).</summary>
    DistanceInterval = 2,

    /// <summary>When the value crosses threshold limits (bit value 4).</summary>
    ThresholdLimits = 4,

    /// <summary>When the value changes (bit value 8).</summary>
    OnChange = 8,

    /// <summary>The value is a total (bit value 16).</summary>
    Total = 16,
}
