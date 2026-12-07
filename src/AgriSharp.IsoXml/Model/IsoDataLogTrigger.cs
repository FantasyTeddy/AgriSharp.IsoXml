using System;
using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>A data log trigger (<c>DLT</c>): how a task controller is to log the values of a DDI during a task.</summary>
[IsoElement("DLT")]
public sealed partial class IsoDataLogTrigger : IsoElement
{
    /// <summary>The DDI to log. ISO: DLT.A <c>DataLogDDI</c>.</summary>
    [IsoAttr("A", Required = true)]
    public partial IsoDdi Ddi { get; set; }

    /// <summary>When to log, a set of bits, 1 to 31. ISO: DLT.B <c>DataLogMethod</c>.</summary>
    [IsoAttr("B", Required = true, Min = 1, Max = 31)]
    public partial IsoTriggerMethods TriggerMethods { get; set; }

    /// <summary>
    /// The distance between values, 0 to 1000000; in millimetres according to the implementations we know (the schema
    /// gives no unit). ISO: DLT.C <c>DataLogDistanceInterval</c>.
    /// </summary>
    [IsoAttr("C", Min = 0, Max = 1000000)]
    public partial int? DistanceInterval { get; set; }

    /// <summary>
    /// The time between values; the file holds whole milliseconds (the unit according to the implementations we know),
    /// from 0 to 60000. ISO: DLT.D <c>DataLogTimeInterval</c>.
    /// </summary>
    /// <exception cref="ArgumentException">The value is not a whole number of milliseconds.</exception>
    [IsoAttr("D", TimeUnit = IsoTimeUnit.Milliseconds, Signed = true, Min = 0, Max = 60000)]
    public partial TimeSpan? TimeInterval { get; set; }

    /// <summary>The raw value below which to log. ISO: DLT.E <c>DataLogThresholdMinimum</c>.</summary>
    [IsoAttr("E", Min = -2147483647, Max = 2147483647)]
    public partial int? ThresholdMinimum { get; set; }

    /// <summary>The raw value above which to log. ISO: DLT.F <c>DataLogThresholdMaximum</c>.</summary>
    [IsoAttr("F", Min = -2147483647, Max = 2147483647)]
    public partial int? ThresholdMaximum { get; set; }

    /// <summary>The raw change of the value at which to log. ISO: DLT.G <c>DataLogThresholdChange</c>.</summary>
    [IsoAttr("G", Min = -2147483647, Max = 2147483647)]
    public partial int? ThresholdChange { get; set; }

    /// <summary>The device element (<c>DET</c>) whose value to log. ISO: DLT.H <c>DeviceElementIdRef</c>.</summary>
    [IsoAttr("H")]
    public partial Ref<IsoDeviceElement>? DeviceElement { get; set; }

    /// <summary>The value presentation (<c>VPN</c>) to show the values with. ISO: DLT.I <c>ValuePresentationIdRef</c>.</summary>
    [IsoAttr("I")]
    public partial Ref<IsoValuePresentation>? ValuePresentation { get; set; }

    /// <summary>The PGN to log the value from, 0 to 262143. ISO: DLT.J <c>DataLogPGN</c>.</summary>
    [IsoAttr("J", Min = 0, Max = 262143)]
    public partial uint? Pgn { get; set; }

    /// <summary>The first bit of the value in the PGN, 0 to 63. ISO: DLT.K <c>DataLogPGNStartBit</c>.</summary>
    [IsoAttr("K", Min = 0, Max = 63)]
    public partial byte? PgnStartBit { get; set; }

    /// <summary>The last bit of the value in the PGN, 0 to 63. ISO: DLT.L <c>DataLogPGNStopBit</c>.</summary>
    [IsoAttr("L", Min = 0, Max = 63)]
    public partial byte? PgnStopBit { get; set; }
}
