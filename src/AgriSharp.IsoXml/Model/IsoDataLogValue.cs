using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>A logged value (<c>DLV</c>): a raw integer for a DDI and a device element, like a value of a TimeLog.</summary>
[IsoElement("DLV")]
public sealed partial class IsoDataLogValue : IsoElement
{
    /// <summary>The DDI of the value. ISO: DLV.A <c>ProcessDataDDI</c>.</summary>
    [IsoAttr("A", Required = true)]
    public partial IsoDdi Ddi { get; set; }

    /// <summary>The raw value. ISO: DLV.B <c>ProcessDataValue</c>.</summary>
    [IsoAttr("B", Required = true, Min = -2147483648, Max = 2147483647)]
    public partial int Value { get; set; }

    /// <summary>The device element (<c>DET</c>) the value is for. ISO: DLV.C <c>DeviceElementIdRef</c>.</summary>
    [IsoAttr("C", Required = true)]
    public partial Ref<IsoDeviceElement>? DeviceElement { get; set; }

    /// <summary>The PGN the value was logged from, 0 to 262143. ISO: DLV.D <c>DataLogPGN</c>.</summary>
    [IsoAttr("D", Min = 0, Max = 262143)]
    public partial uint? Pgn { get; set; }

    /// <summary>The first bit of the value in the PGN, 0 to 63. ISO: DLV.E <c>DataLogPGNStartBit</c>.</summary>
    [IsoAttr("E", Min = 0, Max = 63)]
    public partial byte? PgnStartBit { get; set; }

    /// <summary>The last bit of the value in the PGN, 0 to 63. ISO: DLV.F <c>DataLogPGNStopBit</c>.</summary>
    [IsoAttr("F", Min = 0, Max = 63)]
    public partial byte? PgnStopBit { get; set; }
}
