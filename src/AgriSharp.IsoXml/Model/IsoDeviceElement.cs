using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>
/// An element of a device (<c>DET</c>), e.g. a function, a section or a bin. Each names its parent by
/// <see cref="ParentObjectId"/>, and refers to process data and properties of the device by
/// <see cref="ObjectReferences"/>.
/// </summary>
[IsoElement("DET")]
public sealed partial class IsoDeviceElement : IsoElement, IIsoIdentifiable, IIsoDesignated
{
    /// <summary>The ID. ISO: DET.A <c>DeviceElementId</c>.</summary>
    [IsoAttr("A", Required = true)]
    public partial IsoId? Id { get; set; }

    /// <summary>The object ID within the device, 1 to 65534. ISO: DET.B <c>DeviceElementObjectId</c>.</summary>
    [IsoAttr("B", Required = true, Min = 1, Max = 65534)]
    public partial ushort ObjectId { get; set; }

    /// <summary>The kind of element. ISO: DET.C <c>DeviceElementType</c>.</summary>
    [IsoAttr("C", Required = true)]
    public partial IsoDeviceElementType Type { get; set; }

    /// <summary>The name of the element. ISO: DET.D <c>DeviceElementDesignator</c>.</summary>
    [IsoAttr("D", MaxLength = 32)]
    public partial string? Designator { get; set; }

    /// <summary>The number of the element, 0 to 4095. ISO: DET.E <c>DeviceElementNumber</c>.</summary>
    [IsoAttr("E", Required = true, Min = 0, Max = 4095)]
    public partial ushort Number { get; set; }

    /// <summary>
    /// The object ID of the parent element within the device, 0 to 65534. ISO: DET.F <c>ParentObjectId</c>.
    /// </summary>
    [IsoAttr("F", Required = true, Min = 0, Max = 65534)]
    public partial ushort ParentObjectId { get; set; }

    /// <summary>The references to objects of the device, by object ID (<c>DOR</c>).</summary>
    [IsoChild]
    public partial IsoList<IsoDeviceObjectReference> ObjectReferences { get; }
}

/// <summary>A reference from a device element to another object of its device, by object ID (<c>DOR</c>).</summary>
[IsoElement("DOR")]
public sealed partial class IsoDeviceObjectReference : IsoElement
{
    /// <summary>The object ID of the referenced object, 1 to 65534. ISO: DOR.A <c>DeviceObjectId</c>.</summary>
    [IsoAttr("A", Required = true, Min = 1, Max = 65534)]
    public partial ushort ObjectId { get; set; }
}

/// <summary>The kind of a device element (DET.C <c>DeviceElementType</c>), as the schema labels the values.</summary>
public enum IsoDeviceElementType : byte
{
    /// <summary>The device itself (value 1).</summary>
    Device = 1,

    /// <summary>A function (value 2).</summary>
    Function = 2,

    /// <summary>A bin (value 3).</summary>
    Bin = 3,

    /// <summary>A section (value 4).</summary>
    Section = 4,

    /// <summary>A unit (value 5).</summary>
    Unit = 5,

    /// <summary>A connector (value 6).</summary>
    Connector = 6,

    /// <summary>Navigation (value 7).</summary>
    Navigation = 7,
}
