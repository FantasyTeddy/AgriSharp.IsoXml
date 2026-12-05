using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>A customer (<c>CTR</c>).</summary>
[IsoElement("CTR")]
public sealed partial class IsoCustomer : IsoElement, IIsoIdentifiable
{
    /// <summary>The ID. ISO: CTR.A <c>CustomerId</c>.</summary>
    [IsoAttr("A", Required = true)]
    public partial IsoId? Id { get; set; }

    /// <summary>The last name or company name. ISO: CTR.B <c>CustomerLastName</c> (version 3: <c>CustomerDesignator</c>).</summary>
    [IsoAttr("B", Required = true, MaxLength = 32)]
    public partial string? LastName { get; set; }

    /// <summary>The first name. ISO: CTR.C <c>CustomerFirstName</c>.</summary>
    [IsoAttr("C", MaxLength = 32)]
    public partial string? FirstName { get; set; }

    /// <summary>The street. ISO: CTR.D <c>CustomerStreet</c>.</summary>
    [IsoAttr("D", MaxLength = 32)]
    public partial string? Street { get; set; }

    /// <summary>The post office box. ISO: CTR.E <c>CustomerPOBox</c>.</summary>
    [IsoAttr("E", MaxLength = 32)]
    public partial string? POBox { get; set; }

    /// <summary>The postal code. ISO: CTR.F <c>CustomerPostalCode</c>.</summary>
    [IsoAttr("F", MaxLength = 10)]
    public partial string? PostalCode { get; set; }

    /// <summary>The city. ISO: CTR.G <c>CustomerCity</c>.</summary>
    [IsoAttr("G", MaxLength = 32)]
    public partial string? City { get; set; }

    /// <summary>The state. ISO: CTR.H <c>CustomerState</c>.</summary>
    [IsoAttr("H", MaxLength = 32)]
    public partial string? State { get; set; }

    /// <summary>The country. ISO: CTR.I <c>CustomerCountry</c>.</summary>
    [IsoAttr("I", MaxLength = 32)]
    public partial string? Country { get; set; }

    /// <summary>The phone number. ISO: CTR.J <c>CustomerPhone</c>.</summary>
    [IsoAttr("J", MaxLength = 20)]
    public partial string? Phone { get; set; }

    /// <summary>The mobile phone number. ISO: CTR.K <c>CustomerMobile</c>.</summary>
    [IsoAttr("K", MaxLength = 20)]
    public partial string? Mobile { get; set; }

    /// <summary>The fax number. ISO: CTR.L <c>CustomerFax</c>.</summary>
    [IsoAttr("L", MaxLength = 20)]
    public partial string? Fax { get; set; }

    /// <summary>The e-mail address. ISO: CTR.M <c>CustomerEMail</c>.</summary>
    [IsoAttr("M", MaxLength = 64)]
    public partial string? EMail { get; set; }
}
