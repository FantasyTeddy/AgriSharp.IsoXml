using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>A worker allocation (<c>WAN</c>): a worker who is to work or worked on a task.</summary>
[IsoElement("WAN")]
public sealed partial class IsoWorkerAllocation : IsoElement
{
    /// <summary>The worker (<c>WKR</c>). ISO: WAN.A <c>WorkerIdRef</c>.</summary>
    [IsoAttr("A", Required = true)]
    public partial Ref<IsoWorker>? Worker { get; set; }

    /// <summary>When the allocation applies (<c>ASP</c>).</summary>
    [IsoChild(Max = 1)]
    public partial IsoList<IsoAllocationStamp> AllocationStamps { get; }
}
