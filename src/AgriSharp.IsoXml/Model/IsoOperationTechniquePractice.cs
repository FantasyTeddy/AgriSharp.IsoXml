using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>The cultural practice of a task, and optionally its operation technique (<c>OTP</c>).</summary>
[IsoElement("OTP")]
public sealed partial class IsoOperationTechniquePractice : IsoElement
{
    /// <summary>The cultural practice (<c>CPC</c>). ISO: OTP.A <c>CulturalPracticeIdRef</c>.</summary>
    [IsoAttr("A", Required = true)]
    public partial Ref<IsoCulturalPractice>? CulturalPractice { get; set; }

    /// <summary>The operation technique (<c>OTQ</c>). ISO: OTP.B <c>OperationTechniqueIdRef</c>.</summary>
    [IsoAttr("B")]
    public partial Ref<IsoOperationTechnique>? OperationTechnique { get; set; }
}
