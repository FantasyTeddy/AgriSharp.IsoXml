using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>An operation technique of a cultural practice (<c>OTR</c>).</summary>
[IsoElement("OTR")]
public sealed partial class IsoOperationTechniqueReference : IsoElement
{
    /// <summary>The operation technique (<c>OTQ</c>). ISO: OTR.A <c>OperationTechniqueIdRef</c>.</summary>
    [IsoAttr("A", Required = true)]
    public partial Ref<IsoOperationTechnique>? OperationTechnique { get; set; }
}
