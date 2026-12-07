using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>
/// A device allocation (<c>DAN</c>): a device that is to be or was used in a task, identified by its NAME, optionally
/// only the bits a mask selects.
/// </summary>
[IsoElement("DAN")]
public sealed partial class IsoDeviceAllocation : IsoElement
{
    /// <summary>
    /// The NAME of the device's control function. ISO: DAN.A <c>ClientNAMEValue</c> (version 3:
    /// <c>WorkingSetMasterNameValue</c>).
    /// </summary>
    [IsoAttr("A", Required = true)]
    public partial IsoName ClientName { get; set; }

    /// <summary>
    /// The bits of <see cref="ClientName"/> that must match. ISO: DAN.B <c>ClientNAMEMask</c> (version 3:
    /// <c>WorkingSetMasterNameMask</c>).
    /// </summary>
    [IsoAttr("B")]
    public partial IsoName? ClientNameMask { get; set; }

    /// <summary>The device (<c>DVC</c>). ISO: DAN.C <c>DeviceIdRef</c>.</summary>
    [IsoAttr("C")]
    public partial Ref<IsoDevice>? Device { get; set; }

    /// <summary>When the allocation applies (<c>ASP</c>).</summary>
    [IsoChild(Max = 1)]
    public partial IsoList<IsoAllocationStamp> AllocationStamps { get; }
}
