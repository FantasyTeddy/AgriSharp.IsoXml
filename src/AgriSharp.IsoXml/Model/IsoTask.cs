using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>A task (<c>TSK</c>).</summary>
/// <remarks>
/// Some child elements of a task (OTP, WAN, CAN) are not mapped yet; they are preserved as unknown content.
/// </remarks>
[IsoElement("TSK")]
public sealed partial class IsoTask : IsoElement, IIsoIdentifiable
{
    /// <summary>The ID. ISO: TSK.A <c>TaskId</c>.</summary>
    [IsoAttr("A", Required = true)]
    public partial IsoId? Id { get; set; }

    /// <summary>The name. ISO: TSK.B <c>TaskDesignator</c>.</summary>
    [IsoAttr("B", MaxLength = 32)]
    public partial string? Designator { get; set; }

    /// <summary>The customer. ISO: TSK.C <c>CustomerIdRef</c>.</summary>
    [IsoAttr("C")]
    public partial Ref<IsoCustomer>? Customer { get; set; }

    /// <summary>The farm. ISO: TSK.D <c>FarmIdRef</c>.</summary>
    [IsoAttr("D")]
    public partial Ref<IsoFarm>? Farm { get; set; }

    /// <summary>The partfield the task is for. ISO: TSK.E <c>PartfieldIdRef</c>.</summary>
    [IsoAttr("E")]
    public partial Ref<IsoPartfield>? Partfield { get; set; }

    /// <summary>The status. ISO: TSK.G <c>TaskStatus</c>.</summary>
    [IsoAttr("G", Required = true)]
    public partial IsoTaskStatus Status { get; set; }

    /// <summary>The treatment zone used by default. ISO: TSK.H <c>DefaultTreatmentZoneCode</c>.</summary>
    [IsoAttr("H")]
    public partial byte? DefaultTreatmentZoneCode { get; set; }

    /// <summary>The treatment zone used when the position is lost. ISO: TSK.I <c>PositionLostTreatmentZoneCode</c>.</summary>
    [IsoAttr("I")]
    public partial byte? PositionLostTreatmentZoneCode { get; set; }

    /// <summary>The treatment zone used outside the field. ISO: TSK.J <c>OutOfFieldTreatmentZoneCode</c>.</summary>
    [IsoAttr("J")]
    public partial byte? OutOfFieldTreatmentZoneCode { get; set; }

    /// <summary>The treatment zones (<c>TZN</c>): the values to apply, by zone code.</summary>
    [IsoChild]
    public partial IsoList<IsoTreatmentZone> TreatmentZones { get; }

    /// <summary>The times (<c>TIM</c>): when the task was planned or worked on.</summary>
    [IsoChild]
    public partial IsoList<IsoTime> Times { get; }

    /// <summary>The devices allocated to the task (<c>DAN</c>).</summary>
    [IsoChild]
    public partial IsoList<IsoDeviceAllocation> DeviceAllocations { get; }

    /// <summary>The connections between devices (<c>CNN</c>).</summary>
    [IsoChild]
    public partial IsoList<IsoConnection> Connections { get; }

    /// <summary>The products allocated to the task (<c>PAN</c>).</summary>
    [IsoChild]
    public partial IsoList<IsoProductAllocation> ProductAllocations { get; }

    /// <summary>The data log triggers (<c>DLT</c>): what the task controller is to log.</summary>
    [IsoChild]
    public partial IsoList<IsoDataLogTrigger> DataLogTriggers { get; }

    /// <summary>The TimeLogs (<c>TLG</c>).</summary>
    [IsoChild]
    public partial IsoList<IsoTimeLog> TimeLogs { get; }

    /// <summary>The grids (<c>GRD</c>).</summary>
    [IsoChild]
    public partial IsoList<IsoGrid> Grids { get; }
}

/// <summary>The status of a task (TSK.G <c>TaskStatus</c>).</summary>
public enum IsoTaskStatus : byte
{
    /// <summary>Planned, not started yet (version 3: <c>Initial</c>).</summary>
    Planned = 1,

    /// <summary>Running.</summary>
    Running = 2,

    /// <summary>Paused.</summary>
    Paused = 3,

    /// <summary>Completed (version 3: <c>Finished</c>).</summary>
    Completed = 4,

    /// <summary>A template for creating new tasks.</summary>
    [IsoSince(IsoVersion.V4)]
    Template = 5,

    /// <summary>Canceled.</summary>
    [IsoSince(IsoVersion.V4)]
    Canceled = 6,
}
