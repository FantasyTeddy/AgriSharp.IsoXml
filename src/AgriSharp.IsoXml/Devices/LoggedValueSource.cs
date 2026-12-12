using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Devices;

/// <summary>
/// Where a TimeLog value comes from: the device element that logged it, with the process data or property of its DDI
/// and their value presentation. Found by <see cref="IsoTaskData.FindLoggedSource"/>.
/// </summary>
public sealed class LoggedValueSource
{
    internal LoggedValueSource(DeviceElementTree tree, DeviceElementNode element, DeviceProcessDataNode? processData, DevicePropertyNode? property)
    {
        Tree = tree;
        Element = element;
        ProcessData = processData;
        Property = property;
    }

    /// <summary>The tree of the device that has the element; <see cref="DeviceElementTree.Device"/> is the device.</summary>
    public DeviceElementTree Tree { get; }

    /// <summary>The device element (<c>DET</c>) the value names.</summary>
    public DeviceElementNode Element { get; }

    /// <summary>
    /// The element's first process data (<c>DPD</c>) with the value's DDI, or <see langword="null"/> if it references
    /// none.
    /// </summary>
    public DeviceProcessDataNode? ProcessData { get; }

    /// <summary>
    /// The element's first property (<c>DPT</c>) with the value's DDI, if it references no process data with it;
    /// otherwise <see langword="null"/>.
    /// </summary>
    public DevicePropertyNode? Property { get; }

    /// <summary>
    /// The value presentation (<c>DVP</c>) of <see cref="ProcessData"/>, or of <see cref="Property"/> if there is no
    /// process data; <see langword="null"/> if that names none. Its <c>GetDisplayValue</c> gives a raw value as the
    /// device presents it.
    /// </summary>
    public IsoDeviceValuePresentation? ValuePresentation => ProcessData is { } data ? data.ValuePresentation : Property?.ValuePresentation;
}
