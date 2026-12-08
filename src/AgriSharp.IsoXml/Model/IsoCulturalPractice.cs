using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>A cultural practice (<c>CPC</c>) with the operation techniques it refers to.</summary>
[IsoElement("CPC")]
public sealed partial class IsoCulturalPractice : IsoElement, IIsoIdentifiable, IIsoDesignated
{
    /// <summary>The ID. ISO: CPC.A <c>CulturalPracticeId</c>.</summary>
    [IsoAttr("A", Required = true)]
    public partial IsoId? Id { get; set; }

    /// <summary>The name. ISO: CPC.B <c>CulturalPracticeDesignator</c>.</summary>
    [IsoAttr("B", Required = true, MaxLength = 32)]
    public partial string Designator { get; set; }

    /// <summary>The references to the operation techniques of the practice (<c>OTR</c>).</summary>
    [IsoChild]
    public partial IsoList<IsoOperationTechniqueReference> OperationTechniqueReferences { get; }
}
