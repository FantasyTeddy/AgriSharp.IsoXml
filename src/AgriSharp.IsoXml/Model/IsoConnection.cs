using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>A connection (<c>CNN</c>) between two devices in a task, each at one of its device elements.</summary>
[IsoElement("CNN")]
public sealed partial class IsoConnection : IsoElement
{
    /// <summary>The first device (<c>DVC</c>). ISO: CNN.A <c>DeviceIdRef_0</c>.</summary>
    [IsoAttr("A", Required = true)]
    public partial Ref<IsoDevice>? FirstDevice { get; set; }

    /// <summary>The device element (<c>DET</c>) of the first device. ISO: CNN.B <c>DeviceElementIdRef_0</c>.</summary>
    [IsoAttr("B", Required = true)]
    public partial Ref<IsoDeviceElement>? FirstDeviceElement { get; set; }

    /// <summary>The second device (<c>DVC</c>). ISO: CNN.C <c>DeviceIdRef_1</c>.</summary>
    [IsoAttr("C", Required = true)]
    public partial Ref<IsoDevice>? SecondDevice { get; set; }

    /// <summary>The device element (<c>DET</c>) of the second device. ISO: CNN.D <c>DeviceElementIdRef_1</c>.</summary>
    [IsoAttr("D", Required = true)]
    public partial Ref<IsoDeviceElement>? SecondDeviceElement { get; set; }
}
