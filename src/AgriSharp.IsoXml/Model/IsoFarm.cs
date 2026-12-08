using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>A farm (<c>FRM</c>).</summary>
[IsoElement("FRM")]
public sealed partial class IsoFarm : IsoElement, IIsoIdentifiable, IIsoDesignated
{
    /// <summary>The ID. ISO: FRM.A <c>FarmId</c>.</summary>
    [IsoAttr("A", Required = true)]
    public partial IsoId? Id { get; set; }

    /// <summary>The name. ISO: FRM.B <c>FarmDesignator</c>.</summary>
    [IsoAttr("B", Required = true, MaxLength = 32)]
    public partial string Designator { get; set; }

    /// <summary>The street. ISO: FRM.C <c>FarmStreet</c>.</summary>
    [IsoAttr("C", MaxLength = 32)]
    public partial string? Street { get; set; }

    /// <summary>The post office box. ISO: FRM.D <c>FarmPOBox</c>.</summary>
    [IsoAttr("D", MaxLength = 32)]
    public partial string? POBox { get; set; }

    /// <summary>The postal code. ISO: FRM.E <c>FarmPostalCode</c>.</summary>
    [IsoAttr("E", MaxLength = 10)]
    public partial string? PostalCode { get; set; }

    /// <summary>The city. ISO: FRM.F <c>FarmCity</c>.</summary>
    [IsoAttr("F", MaxLength = 32)]
    public partial string? City { get; set; }

    /// <summary>The state. ISO: FRM.G <c>FarmState</c>.</summary>
    [IsoAttr("G", MaxLength = 32)]
    public partial string? State { get; set; }

    /// <summary>The country. ISO: FRM.H <c>FarmCountry</c>.</summary>
    [IsoAttr("H", MaxLength = 32)]
    public partial string? Country { get; set; }

    /// <summary>The customer who owns the farm. ISO: FRM.I <c>CustomerIdRef</c>.</summary>
    [IsoAttr("I")]
    public partial Ref<IsoCustomer>? Customer { get; set; }
}
