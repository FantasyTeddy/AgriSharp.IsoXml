using System.Collections.Generic;
using System.Collections.ObjectModel;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Internal;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Devices;

/// <summary>
/// The elements of a device as a tree, built by <see cref="IsoDevice.GetElementTree"/>: each element with its parent and
/// children, and the process data and properties it references, each with its value presentation.
/// </summary>
/// <remarks>
/// <para>
/// The tree is a snapshot of the device when it was built; it does not follow later changes. Call
/// <see cref="IsoDevice.GetElementTree"/> again after changing the device.
/// </para>
/// <para>
/// The schema does not define how the object IDs link up; the tree follows implementations. isoxml-go documents object
/// IDs as unique within the device across its elements, process data, properties and value presentations, a parent
/// object ID of 0 as the device itself, and an object reference (<c>DOR</c>) as pointing at a process data or property;
/// ISOv4Plugin links parents and object references the same way. A value presentation object ID points at a value
/// presentation (isoxml-go). Links that break these rules are listed in <see cref="Diagnostics"/> and left out of the
/// tree; an element whose parent cannot be found, or whose parents form a cycle, becomes a root. Objects whose object ID
/// is missing or invalid (reported when the file is read) take no part in the links.
/// </para>
/// </remarks>
public sealed class DeviceElementTree
{
    private readonly Dictionary<ushort, DeviceElementNode> _byObjectId;
    private readonly Dictionary<IsoElement, DeviceElementNode> _byElement;
    private readonly Dictionary<IsoId, DeviceElementNode> _byId;

    internal DeviceElementTree(
        IsoDevice device,
        IReadOnlyList<DeviceElementNode> roots,
        IReadOnlyList<DeviceElementNode> elements,
        Dictionary<ushort, DeviceElementNode> byObjectId,
        Dictionary<IsoElement, DeviceElementNode> byElement,
        Dictionary<IsoId, DeviceElementNode> byId,
        IReadOnlyList<Diagnostic> diagnostics)
    {
        Device = device;
        Roots = roots;
        Elements = elements;
        _byObjectId = byObjectId;
        _byElement = byElement;
        _byId = byId;
        Diagnostics = diagnostics;
    }

    /// <summary>The device.</summary>
    public IsoDevice Device { get; }

    /// <summary>
    /// The top-level elements: those with parent object ID 0, then those whose parent is missing or part of a cycle, in
    /// the device's order.
    /// </summary>
    public IReadOnlyList<DeviceElementNode> Roots { get; }

    /// <summary>All elements, in the order of <see cref="IsoDevice.Elements"/>.</summary>
    public IReadOnlyList<DeviceElementNode> Elements { get; }

    /// <summary>The broken links found while building the tree; empty if every link resolved.</summary>
    public IReadOnlyList<Diagnostic> Diagnostics { get; }

    /// <summary>Finds the element with an object ID (<c>DET.B</c>).</summary>
    /// <returns>
    /// The element, or <see langword="null"/> if no element has the object ID. If several objects share it, the one that
    /// keeps it (see <see cref="IsoXmlDiagnostics.DuplicateObjectId"/>) must be an element.
    /// </returns>
    public DeviceElementNode? FindElement(ushort objectId) => _byObjectId.TryGetValue(objectId, out var node) ? node : null;

    /// <summary>
    /// Finds the element of this device with an ID (<c>DET.A</c>), e.g. the device element a TimeLog value names; with
    /// a duplicate ID, the first element that has it (the tree does not report duplicate IDs).
    /// </summary>
    /// <remarks>
    /// IDs are unique within the task data, not per device, and a TimeLog value names the element only: to find it, ask
    /// the tree of each device in <see cref="IsoTaskData.Devices"/> until one has it.
    /// </remarks>
    /// <returns>The element, or <see langword="null"/> if no element of this device has the ID.</returns>
    public DeviceElementNode? FindElement(IsoId id) => _byId.TryGetValue(id, out var node) ? node : null;

    /// <summary>Finds the node of a device element of <see cref="Device"/>.</summary>
    /// <returns>The node, or <see langword="null"/> if the element was not part of the device when the tree was built.</returns>
    /// <exception cref="System.ArgumentNullException"><paramref name="element"/> is <see langword="null"/>.</exception>
    public DeviceElementNode? FindElement(IsoDeviceElement element)
    {
        Guard.NotNull(element);
        return _byElement.TryGetValue(element, out var node) ? node : null;
    }
}

/// <summary>An element of a <see cref="DeviceElementTree"/>.</summary>
public sealed class DeviceElementNode
{
    private readonly List<DeviceElementNode> _children = [];
    private readonly List<DeviceProcessDataNode> _processData = [];
    private readonly List<DevicePropertyNode> _properties = [];
    private ReadOnlyCollection<DeviceElementNode>? _childrenView;
    private ReadOnlyCollection<DeviceProcessDataNode>? _processDataView;
    private ReadOnlyCollection<DevicePropertyNode>? _propertiesView;

    internal DeviceElementNode(IsoDeviceElement element)
    {
        Element = element;
    }

    /// <summary>The device element (<c>DET</c>).</summary>
    public IsoDeviceElement Element { get; }

    /// <summary>The parent element, or <see langword="null"/> for a root of the tree.</summary>
    public DeviceElementNode? Parent { get; internal set; }

    /// <summary>The child elements, in the order of <see cref="IsoDevice.Elements"/>.</summary>
    public IReadOnlyList<DeviceElementNode> Children => _childrenView!;

    /// <summary>The process data the element references (<c>DOR</c>), in the order of its references.</summary>
    public IReadOnlyList<DeviceProcessDataNode> ProcessData => _processDataView!;

    /// <summary>The properties the element references (<c>DOR</c>), in the order of its references.</summary>
    public IReadOnlyList<DevicePropertyNode> Properties => _propertiesView!;

    /// <summary>
    /// Finds the first process data with a DDI among those the element references, e.g. the one a TimeLog value of
    /// the element with that DDI belongs to.
    /// </summary>
    /// <returns>The process data, or <see langword="null"/> if the element references none with the DDI.</returns>
    /// <remarks>
    /// Implementations (ISOv4Plugin and isoxml-go) tie a TimeLog value to the element's process data this way. isoxml-go,
    /// following IO-Tool, falls back to a property with the DDI if there is no process data: see
    /// <see cref="FindProperty"/>.
    /// </remarks>
    public DeviceProcessDataNode? FindProcessData(IsoDdi ddi)
    {
        foreach (var data in _processData)
        {
            if (data.ProcessData.HasDdi && data.ProcessData.Ddi == ddi)
            {
                return data;
            }
        }

        return null;
    }

    /// <summary>Finds the first property with a DDI among those the element references.</summary>
    /// <returns>The property, or <see langword="null"/> if the element references none with the DDI.</returns>
    public DevicePropertyNode? FindProperty(IsoDdi ddi)
    {
        foreach (var property in _properties)
        {
            if (property.Property.HasDdi && property.Property.Ddi == ddi)
            {
                return property;
            }
        }

        return null;
    }

    internal List<DeviceElementNode> ChildList => _children;

    internal List<DeviceProcessDataNode> ProcessDataList => _processData;

    internal List<DevicePropertyNode> PropertyList => _properties;

    /// <summary>Makes the lists visible, read-only, once the builder is done.</summary>
    internal void Freeze()
    {
        _childrenView = _children.AsReadOnly();
        _processDataView = _processData.AsReadOnly();
        _propertiesView = _properties.AsReadOnly();
    }
}

/// <summary>A process data of a device element in a <see cref="DeviceElementTree"/>, with its value presentation.</summary>
public sealed class DeviceProcessDataNode
{
    internal DeviceProcessDataNode(IsoDeviceProcessData processData, IsoDeviceValuePresentation? valuePresentation)
    {
        ProcessData = processData;
        ValuePresentation = valuePresentation;
    }

    /// <summary>The process data (<c>DPD</c>).</summary>
    public IsoDeviceProcessData ProcessData { get; }

    /// <summary>
    /// The value presentation (<c>DVP</c>) its <see cref="IsoDeviceProcessData.ValuePresentationObjectId"/> names, or
    /// <see langword="null"/> if it names none or one that cannot be found.
    /// </summary>
    public IsoDeviceValuePresentation? ValuePresentation { get; }
}

/// <summary>A property of a device element in a <see cref="DeviceElementTree"/>, with its value presentation.</summary>
public sealed class DevicePropertyNode
{
    internal DevicePropertyNode(IsoDeviceProperty property, IsoDeviceValuePresentation? valuePresentation)
    {
        Property = property;
        ValuePresentation = valuePresentation;
    }

    /// <summary>The property (<c>DPT</c>).</summary>
    public IsoDeviceProperty Property { get; }

    /// <summary>
    /// The value presentation (<c>DVP</c>) its <see cref="IsoDeviceProperty.ValuePresentationObjectId"/> names, or
    /// <see langword="null"/> if it names none or one that cannot be found.
    /// </summary>
    public IsoDeviceValuePresentation? ValuePresentation { get; }
}
