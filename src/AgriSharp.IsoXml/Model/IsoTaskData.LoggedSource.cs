using System.Linq;
using AgriSharp.IsoXml.Devices;
using AgriSharp.IsoXml.Internal;
using AgriSharp.IsoXml.TimeLogs;

namespace AgriSharp.IsoXml.Model;

public sealed partial class IsoTaskData
{
    /// <summary>
    /// Finds where a TimeLog value comes from. It finds the device element (<c>DET</c>) the value names, in the tree of
    /// the device that has it. It then takes the element's process data (<c>DPD</c>) with the value's DDI or, if there
    /// is none, a property (<c>DPT</c>) with the DDI, and that one's value presentation (<c>DVP</c>).
    /// </summary>
    /// <param name="definition">The value, e.g. from <c>TimeLogReader.Header.ValueDefinitions</c>.</param>
    /// <returns>
    /// The source, or <see langword="null"/> if the definition names no valid DDI or device element, names a PGN, or no
    /// device has the element. The element is found even if it references neither process data nor a property with
    /// the DDI.
    /// </returns>
    /// <remarks>
    /// <para>
    /// The value names its element and DDI (<c>DLV</c>), but the standard does not say which of the element's process
    /// data or properties gives its presentation. Implementations (ISOv4Plugin and isoxml-go) take the element's process
    /// data with the DDI; isoxml-go, following IO-Tool, falls back to a property with the DDI if there is no process
    /// data. If several elements have the ID (reported as ISOX2002), the first device in <see cref="Devices"/> that has
    /// one is used, and its first element with the ID.
    /// </para>
    /// <para>
    /// Each call builds the device's tree again, so the result is a snapshot of the device at that time, and results of
    /// different calls do not share tree nodes: to tell whether two values come from the same element, compare
    /// <c>source.Element.Element</c>. To look up many values, look up each definition once and keep the results. Broken
    /// links within the device can leave process data, a property or a presentation unfound; they are listed in
    /// <c>source.Tree.Diagnostics</c>.
    /// </para>
    /// </remarks>
    /// <exception cref="System.ArgumentNullException"><paramref name="definition"/> is <see langword="null"/>.</exception>
    public LoggedValueSource? FindLoggedSource(TimeLogValueDefinition definition)
    {
        Guard.NotNull(definition);
        if (definition.Pgn is not null || definition.Ddi is not { } ddi || definition.DeviceElementId is not { } id)
        {
            return null;
        }

        foreach (var device in Devices.Where(d => d.Elements.Any(e => e.Id == id)))
        {
            var tree = device.GetElementTree();
            if (tree.FindElement(id) is { } element)
            {
                var processData = element.FindProcessData(ddi);
                return new LoggedValueSource(tree, element, processData, processData is null ? element.FindProperty(ddi) : null);
            }
        }

        return null;
    }
}
