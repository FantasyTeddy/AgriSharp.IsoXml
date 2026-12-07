using System;
using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>
/// An allocation stamp (<c>ASP</c>): when, and optionally where, an allocation such as a device or product allocation
/// applies.
/// </summary>
[IsoElement("ASP")]
public sealed partial class IsoAllocationStamp : IsoElement
{
    /// <summary>The start. ISO: ASP.A <c>Start</c>.</summary>
    [IsoAttr("A", Required = true)]
    public partial IsoDateTime Start { get; set; }

    /// <summary>The stop. ISO: ASP.B <c>Stop</c>.</summary>
    [IsoAttr("B")]
    public partial IsoDateTime? Stop { get; set; }

    /// <summary>
    /// The duration; the file holds whole seconds (the unit according to the implementations we know), from 0 to
    /// 4294967294. ISO: ASP.C <c>Duration</c>.
    /// </summary>
    /// <exception cref="ArgumentException">The value is negative or not a whole number of seconds.</exception>
    [IsoAttr("C", TimeUnit = IsoTimeUnit.Seconds, Min = 0, Max = 4294967294)]
    public partial TimeSpan? Duration { get; set; }

    /// <summary>Whether the stamp is planned or effective. ISO: ASP.D <c>Type</c>.</summary>
    [IsoAttr("D", Required = true)]
    public partial IsoAllocationStampType Type { get; set; }

    /// <summary>The positions (<c>PTN</c>): at the start, and at the stop if there is a second one.</summary>
    [IsoChild(Max = 2, MaxV3 = 1)]
    public partial IsoList<IsoPosition> Positions { get; }
}

/// <summary>Whether an <see cref="IsoAllocationStamp"/> is planned or effective (ASP.D <c>Type</c>).</summary>
public enum IsoAllocationStampType : byte
{
    /// <summary>Planned.</summary>
    Planned = 1,

    /// <summary>Effective: the allocation took place.</summary>
    Effective = 4,
}
