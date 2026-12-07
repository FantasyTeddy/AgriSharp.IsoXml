using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>
/// A process data variable (<c>PDV</c>): a value to apply, such as a rate, given as a raw integer for a DDI, like a
/// value of a TimeLog.
/// </summary>
/// <remarks>
/// The schema lets a variable contain further variables (<see cref="ProcessDataVariables"/>); what they mean is not
/// stated there.
/// </remarks>
[IsoElement("PDV")]
public sealed partial class IsoProcessDataVariable : IsoElement
{
    /// <summary>The DDI of the value. ISO: PDV.A <c>ProcessDataDDI</c>.</summary>
    [IsoAttr("A", Required = true)]
    public partial IsoDdi Ddi { get; set; }

    /// <summary>The raw value. ISO: PDV.B <c>ProcessDataValue</c>.</summary>
    [IsoAttr("B", Required = true, Min = -2147483648, Max = 2147483647)]
    public partial int Value { get; set; }

    /// <summary>The product the value is for (<c>PDT</c>). ISO: PDV.C <c>ProductIdRef</c>.</summary>
    [IsoAttr("C")]
    public partial Ref<IsoProduct>? Product { get; set; }

    /// <summary>The device element the value is for (<c>DET</c>). ISO: PDV.D <c>DeviceElementIdRef</c>.</summary>
    [IsoAttr("D")]
    public partial Ref<IsoDeviceElement>? DeviceElement { get; set; }

    /// <summary>The value presentation (<c>VPN</c>) to show the value with. ISO: PDV.E <c>ValuePresentationIdRef</c>.</summary>
    [IsoAttr("E")]
    public partial Ref<IsoValuePresentation>? ValuePresentation { get; set; }

    /// <summary>ISO: PDV.F <c>ActualCulturalPracticeValue</c> (version 4).</summary>
    [IsoAttr("F", Since = IsoVersion.V4, Min = -2147483648, Max = 2147483647)]
    public partial int? ActualCulturalPracticeValue { get; set; }

    /// <summary>ISO: PDV.G <c>ElementTypeInstanceValue</c> (version 4).</summary>
    [IsoAttr("G", Since = IsoVersion.V4, Min = -2147483648, Max = 2147483647)]
    public partial int? ElementTypeInstanceValue { get; set; }

    /// <summary>The variables this one contains (<c>PDV</c>).</summary>
    [IsoChild]
    public partial IsoList<IsoProcessDataVariable> ProcessDataVariables { get; }
}
