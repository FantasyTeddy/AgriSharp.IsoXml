using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>
/// A product allocation (<c>PAN</c>): a product that is to be or was put into, taken out of, or left in a device
/// element during a task.
/// </summary>
[IsoElement("PAN")]
public sealed partial class IsoProductAllocation : IsoElement
{
    /// <summary>The product (<c>PDT</c>). ISO: PAN.A <c>ProductIdRef</c>.</summary>
    [IsoAttr("A", Required = true)]
    public partial Ref<IsoProduct>? Product { get; set; }

    /// <summary>The DDI of <see cref="QuantityValue"/>. ISO: PAN.B <c>QuantityDDI</c> (version 3: <c>AmountDDI</c>).</summary>
    [IsoAttr("B")]
    public partial IsoDdi? QuantityDdi { get; set; }

    /// <summary>
    /// The raw quantity, 0 to 2147483647, for <see cref="QuantityDdi"/>. ISO: PAN.C <c>QuantityValue</c> (version 3:
    /// <c>AmountValue</c>).
    /// </summary>
    [IsoAttr("C", Min = 0, Max = 2147483647)]
    public partial int? QuantityValue { get; set; }

    /// <summary>How the product is transferred. ISO: PAN.D <c>TransferMode</c>.</summary>
    [IsoAttr("D")]
    public partial IsoTransferMode? TransferMode { get; set; }

    /// <summary>The device element (<c>DET</c>). ISO: PAN.E <c>DeviceElementIdRef</c>.</summary>
    [IsoAttr("E")]
    public partial Ref<IsoDeviceElement>? DeviceElement { get; set; }

    /// <summary>The value presentation (<c>VPN</c>) to show the quantity with. ISO: PAN.F <c>ValuePresentationIdRef</c>.</summary>
    [IsoAttr("F")]
    public partial Ref<IsoValuePresentation>? ValuePresentation { get; set; }

    /// <summary>The product (<c>PDT</c>) of the sub-type. ISO: PAN.G <c>ProductSubTypeIdRef</c> (version 4).</summary>
    [IsoAttr("G", Since = IsoVersion.V4)]
    public partial Ref<IsoProduct>? ProductSubType { get; set; }

    /// <summary>When the allocation applies (<c>ASP</c>).</summary>
    [IsoChild(Max = 1)]
    public partial IsoList<IsoAllocationStamp> AllocationStamps { get; }
}

/// <summary>How a product is transferred (PAN.D <c>TransferMode</c>).</summary>
public enum IsoTransferMode : byte
{
    /// <summary>Filling: the product is put into the device element.</summary>
    Filling = 1,

    /// <summary>Emptying: the product is taken out of the device element.</summary>
    Emptying = 2,

    /// <summary>Remainder: the product is left in the device element.</summary>
    [IsoSince(IsoVersion.V4)]
    Remainder = 3,
}
