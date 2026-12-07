using System;
using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>
/// A time (<c>TIM</c>): a period of a task, such as one in which it was worked on, with the positions at its start and
/// stop and the values logged at its end.
/// </summary>
[IsoElement("TIM")]
public sealed partial class IsoTime : IsoElement
{
    /// <summary>The start. ISO: TIM.A <c>Start</c>.</summary>
    [IsoAttr("A", Required = true)]
    public partial IsoDateTime Start { get; set; }

    /// <summary>The stop. ISO: TIM.B <c>Stop</c>.</summary>
    [IsoAttr("B")]
    public partial IsoDateTime? Stop { get; set; }

    /// <summary>
    /// The duration; the file holds whole seconds (the unit according to the implementations we know), from 0 to
    /// 4294967294. ISO: TIM.C <c>Duration</c>.
    /// </summary>
    /// <exception cref="ArgumentException">The value is negative or not a whole number of seconds.</exception>
    [IsoAttr("C", TimeUnit = IsoTimeUnit.Seconds, Min = 0, Max = 4294967294)]
    public partial TimeSpan? Duration { get; set; }

    /// <summary>What kind of time it is. ISO: TIM.D <c>Type</c>.</summary>
    [IsoAttr("D", Required = true)]
    public partial IsoTimeType Type { get; set; }

    /// <summary>The positions (<c>PTN</c>): at the start, and at the stop if there is a second one.</summary>
    [IsoChild]
    public partial IsoList<IsoPosition> Positions { get; }

    /// <summary>The values logged for the time (<c>DLV</c>), such as totals at its end.</summary>
    [IsoChild]
    public partial IsoList<IsoDataLogValue> DataLogValues { get; }
}

/// <summary>What kind of time a <see cref="IsoTime"/> is (TIM.D <c>Type</c>).</summary>
public enum IsoTimeType : byte
{
    /// <summary>Planned.</summary>
    Planned = 1,

    /// <summary>Preliminary.</summary>
    Preliminary = 2,

    /// <summary>Preparation (version 3 only; version 4 does not define the value).</summary>
    [IsoUntil(IsoVersion.V3)]
    Preparation = 3,

    /// <summary>Effective: the task was worked on.</summary>
    Effective = 4,

    /// <summary>Ineffective: the task was interrupted.</summary>
    Ineffective = 5,

    /// <summary>Repair.</summary>
    Repair = 6,

    /// <summary>Clearing.</summary>
    Clearing = 7,

    /// <summary>Powered down.</summary>
    [IsoSince(IsoVersion.V4)]
    PoweredDown = 8,
}
