using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>A group of links of one kind (<c>LGP</c>, version 4), in <see cref="IsoLinkList"/>.</summary>
[IsoElement("LGP", Since = IsoVersion.V4)]
public sealed partial class IsoLinkGroup : IsoElement, IIsoIdentifiable, IIsoDesignated
{
    /// <summary>The ID. ISO: LGP.A <c>LinkGroupId</c>.</summary>
    [IsoAttr("A", Required = true)]
    public partial IsoId? Id { get; set; }

    /// <summary>The kind of the link values. ISO: LGP.B <c>LinkGroupType</c>.</summary>
    [IsoAttr("B", Required = true)]
    public partial IsoLinkGroupType Type { get; set; }

    /// <summary>The GS1 Global Location Number of a manufacturer. ISO: LGP.C <c>ManufacturerGLN</c>.</summary>
    [IsoAttr("C", MaxLength = 64)]
    public partial string? ManufacturerGln { get; set; }

    /// <summary>The namespace of the link values. ISO: LGP.D <c>LinkGroupNamespace</c>.</summary>
    [IsoAttr("D", MaxLength = 255)]
    public partial string? Namespace { get; set; }

    /// <summary>The name. ISO: LGP.E <c>LinkGroupDesignator</c>.</summary>
    [IsoAttr("E", MaxLength = 32)]
    public partial string? Designator { get; set; }

    /// <summary>The links (<c>LNK</c>).</summary>
    [IsoChild]
    public partial IsoList<IsoLink> Links { get; }
}

/// <summary>The kind of the link values of a group (LGP.B <c>LinkGroupType</c>); the names follow the schema's labels.</summary>
public enum IsoLinkGroupType : byte
{
    /// <summary>UUIDs.</summary>
    Uuids = 1,

    /// <summary>Manufacturer-proprietary values.</summary>
    ManufacturerProprietary = 2,

    /// <summary>Unique resolvable URIs.</summary>
    UniqueResolvableUris = 3,

    /// <summary>Informational resolvable URIs.</summary>
    InformationalResolvableUris = 4,
}
