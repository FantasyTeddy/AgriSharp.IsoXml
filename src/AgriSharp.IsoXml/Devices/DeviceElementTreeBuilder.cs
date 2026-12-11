using System;
using System.Collections.Generic;
using System.Globalization;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Devices;

/// <summary>Builds a <see cref="DeviceElementTree"/> from a device.</summary>
internal sealed class DeviceElementTreeBuilder
{
    private static readonly IEqualityComparer<IsoElement> ByReference = PlacementSnapshot.ReferenceComparer.Instance;

    private readonly IsoDevice _device;
    private readonly Func<IsoElement, DiagnosticLocation> _locate;
    private readonly string _deviceName;
    private readonly Dictionary<ushort, IsoElement> _objects = [];
    private readonly Dictionary<ushort, DeviceElementNode> _elementsByObjectId = [];
    private readonly Dictionary<IsoElement, DeviceElementNode> _elementsByElement = new(ByReference);
    private readonly Dictionary<IsoId, DeviceElementNode> _elementsById = [];
    private readonly Dictionary<IsoElement, IsoDeviceValuePresentation?> _presentations = new(ByReference);
    private readonly List<Diagnostic> _diagnostics = [];

    private DeviceElementTreeBuilder(IsoDevice device, Func<IsoElement, DiagnosticLocation> locate)
    {
        _device = device;
        _locate = locate;
        _deviceName = ElementLocation.Describe(device);
    }

    /// <summary>Builds the tree of a device on its own: its diagnostics locate elements from the root of the model.</summary>
    public static DeviceElementTree Build(IsoDevice device) => Build(device, element => ElementLocation.For(element));

    /// <summary>Builds the tree of a device, locating the elements of its diagnostics with <paramref name="locate"/>.</summary>
    public static DeviceElementTree Build(IsoDevice device, Func<IsoElement, DiagnosticLocation> locate) =>
        new DeviceElementTreeBuilder(device, locate).Build();

    /// <summary>
    /// Reports the broken links within each device of the task data (ISOX2007 to ISOX2010), as loading, validation and
    /// saving do, locating the elements with <paramref name="locate"/>.
    /// </summary>
    public static void Check(IsoTaskData taskData, Func<IsoElement, DiagnosticLocation> locate, List<Diagnostic> diagnostics)
    {
        foreach (var device in taskData.Devices)
        {
            diagnostics.AddRange(Build(device, locate).Diagnostics);
        }
    }

    private DeviceElementTree Build()
    {
        // One object ID namespace for all objects of the device. Objects are registered by type in the schema's order
        // of the lists (DET, DPT, DPD, DVP) and in document order within each; the first to claim an ID keeps it.
        // An object whose ID is missing or invalid has none.
        foreach (var element in _device.Elements)
        {
            AddObject(element, element.HasObjectId, element.ObjectId);
        }

        foreach (var property in _device.Properties)
        {
            AddObject(property, property.HasObjectId, property.ObjectId);
        }

        foreach (var data in _device.ProcessData)
        {
            AddObject(data, data.HasObjectId, data.ObjectId);
        }

        foreach (var presentation in _device.ValuePresentations)
        {
            AddObject(presentation, presentation.HasObjectId, presentation.ObjectId);
        }

        // Every process data and property names its presentation, whether or not an element references it.
        foreach (var property in _device.Properties)
        {
            _presentations[property] = Presentation(property, "E", property.ValuePresentationObjectId);
        }

        foreach (var data in _device.ProcessData)
        {
            _presentations[data] = Presentation(data, "F", data.ValuePresentationObjectId);
        }

        var nodes = new List<DeviceElementNode>(_device.Elements.Count);
        foreach (var element in _device.Elements)
        {
            var node = new DeviceElementNode(element);
            nodes.Add(node);
            _elementsByElement[element] = node;
            if (element.Id is { } id && !_elementsById.ContainsKey(id))
            {
                _elementsById[id] = node;
            }
            if (element.HasObjectId
                && _objects.TryGetValue(element.ObjectId, out var first)
                && ReferenceEquals(first, element))
            {
                _elementsByObjectId[element.ObjectId] = node;
            }
        }

        var roots = LinkParents(nodes);
        foreach (var node in nodes)
        {
            LinkObjects(node);
            node.Freeze();
        }

        return new DeviceElementTree(
            _device,
            roots.AsReadOnly(),
            nodes.AsReadOnly(),
            _elementsByObjectId,
            _elementsByElement,
            _elementsById,
            _diagnostics.AsReadOnly());
    }

    private void AddObject(IsoElement element, bool hasObjectId, ushort objectId)
    {
        if (!hasObjectId || !IsObjectId(objectId))
        {
            // Missing, invalid or out of range: reported when read or written.
            return;
        }

        if (_objects.ContainsKey(objectId))
        {
            Report(IsoXmlDiagnostics.DuplicateObjectId, element, Text(objectId), _deviceName);
            return;
        }

        _objects[objectId] = element;
    }

    private List<DeviceElementNode> LinkParents(List<DeviceElementNode> nodes)
    {
        var roots = new List<DeviceElementNode>();
        var orphans = new List<DeviceElementNode>();
        foreach (var node in nodes)
        {
            var element = node.Element;
            var parentId = element.ParentObjectId;
            if (!element.HasParentObjectId || (parentId != 0 && !IsObjectId(parentId)))
            {
                // Missing, invalid or out of range: reported when read or written; the element cannot be placed.
                orphans.Add(node);
            }
            else if (parentId == 0)
            {
                roots.Add(node);
            }
            else if (!_objects.TryGetValue(parentId, out var parent))
            {
                Report(IsoXmlDiagnostics.UnresolvedObjectId, element, element.AttributeName("F"), Text(parentId), _deviceName);
                orphans.Add(node);
            }
            else if (parent is not IsoDeviceElement parentElement)
            {
                Report(IsoXmlDiagnostics.ObjectTypeMismatch, element, element.AttributeName("F"), Text(parentId), _deviceName, parent.ElementCode, "DET");
                orphans.Add(node);
            }
            else
            {
                var parentNode = _elementsByElement[parentElement];
                node.Parent = parentNode;
                parentNode.ChildList.Add(node);
            }
        }

        roots.AddRange(orphans);
        var reached = new HashSet<DeviceElementNode>();
        foreach (var root in roots)
        {
            MarkReached(root, reached);
        }

        // What is not reached hangs from a cycle of parents. Cut each cycle at its first element in the device's order.
        var order = new Dictionary<DeviceElementNode, int>();
        for (var i = 0; i < nodes.Count; i++)
        {
            order[nodes[i]] = i;
        }

        foreach (var node in nodes)
        {
            if (reached.Contains(node))
            {
                continue;
            }

            var cut = FirstInCycle(node, order);
            Report(IsoXmlDiagnostics.DeviceElementCycle, cut.Element, ElementLocation.Describe(cut.Element), _deviceName);
            cut.Parent!.ChildList.Remove(cut);
            cut.Parent = null;
            roots.Add(cut);
            MarkReached(cut, reached);
        }

        return roots;
    }

    private static void MarkReached(DeviceElementNode root, HashSet<DeviceElementNode> reached)
    {
        var stack = new Stack<DeviceElementNode>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            if (reached.Add(node))
            {
                foreach (var child in node.ChildList)
                {
                    stack.Push(child);
                }
            }
        }
    }

    // Following the parents from an element that no root reaches ends in a cycle; returns its first element.
    private static DeviceElementNode FirstInCycle(DeviceElementNode start, Dictionary<DeviceElementNode, int> order)
    {
        var seen = new HashSet<DeviceElementNode>();
        var node = start;
        while (seen.Add(node))
        {
            node = node.Parent!;
        }

        var first = node;
        for (var member = node.Parent!; !ReferenceEquals(member, node); member = member.Parent!)
        {
            if (order[member] < order[first])
            {
                first = member;
            }
        }

        return first;
    }

    private void LinkObjects(DeviceElementNode node)
    {
        foreach (var reference in node.Element.ObjectReferences)
        {
            if (!reference.HasObjectId || !IsObjectId(reference.ObjectId))
            {
                // Missing, invalid or out of range: reported when read or written.
                continue;
            }

            var id = reference.ObjectId;
            if (!_objects.TryGetValue(id, out var target))
            {
                Report(IsoXmlDiagnostics.UnresolvedObjectId, reference, reference.AttributeName("A"), Text(id), _deviceName);
            }
            else if (target is IsoDeviceProcessData data)
            {
                node.ProcessDataList.Add(new DeviceProcessDataNode(data, _presentations[data]));
            }
            else if (target is IsoDeviceProperty property)
            {
                node.PropertyList.Add(new DevicePropertyNode(property, _presentations[property]));
            }
            else
            {
                Report(IsoXmlDiagnostics.ObjectTypeMismatch, reference, reference.AttributeName("A"), Text(id), _deviceName, target.ElementCode, "DPD/DPT");
            }
        }
    }

    private IsoDeviceValuePresentation? Presentation(IsoElement owner, string attribute, ushort? objectId)
    {
        if (objectId is not { } id || !IsObjectId(id))
        {
            // None, or out of range: reported when read or written.
            return null;
        }

        if (!_objects.TryGetValue(id, out var target))
        {
            Report(IsoXmlDiagnostics.UnresolvedObjectId, owner, owner.AttributeName(attribute), Text(id), _deviceName);
            return null;
        }

        if (target is not IsoDeviceValuePresentation presentation)
        {
            Report(IsoXmlDiagnostics.ObjectTypeMismatch, owner, owner.AttributeName(attribute), Text(id), _deviceName, target.ElementCode, "DVP");
            return null;
        }

        return presentation;
    }

    private void Report(DiagnosticDescriptor descriptor, IsoElement element, params object?[] args) =>
        _diagnostics.Add(Diagnostic.Create(descriptor, element, _locate(element), args));

    private static string Text(ushort value) => value.ToString(CultureInfo.InvariantCulture);

    // The schema's range of object IDs; 0 and 65535 are outside it (ISOX1010).
    private static bool IsObjectId(ushort value) => value is >= 1 and <= 65534;
}
