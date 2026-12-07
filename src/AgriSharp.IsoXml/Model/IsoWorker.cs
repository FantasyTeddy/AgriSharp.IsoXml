using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>A worker (<c>WKR</c>).</summary>
[IsoElement("WKR")]
public sealed partial class IsoWorker : IsoElement, IIsoIdentifiable
{
    /// <summary>The ID. ISO: WKR.A <c>WorkerId</c>.</summary>
    [IsoAttr("A", Required = true)]
    public partial IsoId? Id { get; set; }

    /// <summary>The last name. ISO: WKR.B <c>WorkerLastName</c> (version 3: <c>WorkerDesignator</c>).</summary>
    [IsoAttr("B", Required = true, MaxLength = 32)]
    public partial string LastName { get; set; }

    /// <summary>The first name. ISO: WKR.C <c>WorkerFirstName</c>.</summary>
    [IsoAttr("C", MaxLength = 32)]
    public partial string? FirstName { get; set; }

    /// <summary>The street. ISO: WKR.D <c>WorkerStreet</c>.</summary>
    [IsoAttr("D", MaxLength = 32)]
    public partial string? Street { get; set; }

    /// <summary>The post office box. ISO: WKR.E <c>WorkerPOBox</c>.</summary>
    [IsoAttr("E", MaxLength = 32)]
    public partial string? POBox { get; set; }

    /// <summary>The postal code. ISO: WKR.F <c>WorkerPostalCode</c>.</summary>
    [IsoAttr("F", MaxLength = 10)]
    public partial string? PostalCode { get; set; }

    /// <summary>The city. ISO: WKR.G <c>WorkerCity</c>.</summary>
    [IsoAttr("G", MaxLength = 32)]
    public partial string? City { get; set; }

    /// <summary>The state. ISO: WKR.H <c>WorkerState</c>.</summary>
    [IsoAttr("H", MaxLength = 32)]
    public partial string? State { get; set; }

    /// <summary>The country. ISO: WKR.I <c>WorkerCountry</c>.</summary>
    [IsoAttr("I", MaxLength = 32)]
    public partial string? Country { get; set; }

    /// <summary>The phone number. ISO: WKR.J <c>WorkerPhone</c>.</summary>
    [IsoAttr("J", MaxLength = 20)]
    public partial string? Phone { get; set; }

    /// <summary>The mobile phone number. ISO: WKR.K <c>WorkerMobile</c>.</summary>
    [IsoAttr("K", MaxLength = 20)]
    public partial string? Mobile { get; set; }

    /// <summary>The licence number. ISO: WKR.L <c>WorkerLicenseNumber</c>.</summary>
    [IsoAttr("L", MaxLength = 32)]
    public partial string? LicenseNumber { get; set; }

    /// <summary>The e-mail address. ISO: WKR.M <c>WorkerEMail</c>.</summary>
    [IsoAttr("M", MaxLength = 64)]
    public partial string? EMail { get; set; }
}
