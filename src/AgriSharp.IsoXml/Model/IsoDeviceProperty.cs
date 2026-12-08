using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>A property of a device (<c>DPT</c>): a value identified by its DDI.</summary>
[IsoElement("DPT")]
public sealed partial class IsoDeviceProperty : IsoElement, IIsoDesignated
{
    /// <summary>The object ID within the device, 1 to 65534. ISO: DPT.A <c>DevicePropertyObjectId</c>.</summary>
    [IsoAttr("A", Required = true, Min = 1, Max = 65534)]
    public partial ushort ObjectId { get; set; }

    /// <summary>The DDI of the value. ISO: DPT.B <c>DevicePropertyDDI</c>.</summary>
    [IsoAttr("B", Required = true)]
    public partial IsoDdi Ddi { get; set; }

    /// <summary>The value, in the range of an <c>int</c>. ISO: DPT.C <c>DevicePropertyValue</c>.</summary>
    [IsoAttr("C", Required = true, Min = -2147483648, Max = 2147483647)]
    public partial int Value { get; set; }

    /// <summary>The name of the property. ISO: DPT.D <c>DevicePropertyDesignator</c>.</summary>
    [IsoAttr("D", MaxLength = 32)]
    public partial string? Designator { get; set; }

    /// <summary>
    /// The object ID of the value presentation (<c>DVP</c>) of the device to show the value with, 1 to 65534.
    /// ISO: DPT.E <c>DeviceValuePresentationObjectId</c>.
    /// </summary>
    [IsoAttr("E", Min = 1, Max = 65534)]
    public partial ushort? ValuePresentationObjectId { get; set; }
}
