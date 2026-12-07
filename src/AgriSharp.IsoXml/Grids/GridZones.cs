using System;
using System.Collections.Generic;
using System.Linq;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Grids;

/// <summary>The treatment zones of a task as grids name them: by their code.</summary>
internal static class GridZones
{
    /// <summary>
    /// The task's zones by code, leaving out codes that several zones have; those are returned in
    /// <paramref name="duplicated"/>.
    /// </summary>
    public static Dictionary<byte, IsoTreatmentZone> Unique(IsoTask task, out HashSet<byte> duplicated)
    {
        var zones = new Dictionary<byte, IsoTreatmentZone>();
        duplicated = [];
        foreach (var zone in task.TreatmentZones.Where(z => z.HasCode))
        {
            if (!duplicated.Contains(zone.Code) && !zones.ContainsKey(zone.Code))
            {
                zones.Add(zone.Code, zone);
            }
            else
            {
                _ = duplicated.Add(zone.Code);
                _ = zones.Remove(zone.Code);
            }
        }

        return zones;
    }

    /// <summary>Reports each duplicated code once, at the second zone that has it.</summary>
    /// <param name="task">The task.</param>
    /// <param name="duplicated">The duplicated codes, from <see cref="Unique"/>.</param>
    /// <param name="report">Reports a diagnostic at an element.</param>
    public static void ReportDuplicates(IsoTask task, HashSet<byte> duplicated, Action<DiagnosticDescriptor, IsoElement, object?[]> report)
    {
        foreach (var zone in task.TreatmentZones.Where(z => z.HasCode && duplicated.Contains(z.Code)).GroupBy(z => z.Code).Select(g => g.ElementAt(1)))
        {
            report(IsoXmlDiagnostics.DuplicateTreatmentZoneCode, zone, [zone.Code, ElementLocation.Describe(task)]);
        }
    }
}
