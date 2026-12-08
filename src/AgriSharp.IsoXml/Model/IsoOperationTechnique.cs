using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>An operation technique (<c>OTQ</c>).</summary>
[IsoElement("OTQ")]
public sealed partial class IsoOperationTechnique : IsoElement, IIsoIdentifiable, IIsoDesignated
{
    /// <summary>The ID. ISO: OTQ.A <c>OperationTechniqueId</c>.</summary>
    [IsoAttr("A", Required = true)]
    public partial IsoId? Id { get; set; }

    /// <summary>The name. ISO: OTQ.B <c>OperationTechniqueDesignator</c>.</summary>
    [IsoAttr("B", Required = true, MaxLength = 32)]
    public partial string Designator { get; set; }
}
