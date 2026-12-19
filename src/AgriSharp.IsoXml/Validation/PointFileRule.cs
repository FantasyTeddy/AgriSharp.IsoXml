using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Validation;

/// <summary>
/// Reads the binary point files that <see cref="PolygonAreaRule"/> does not: those of line strings that are not a
/// polygon's rings, such as guidance lines and tram lines, and those of partfields' own points. What reading finds is
/// reported as for rings (ISOX5028, ISOX5029, ISOX5031, ISOX1008).
/// </summary>
/// <remarks>
/// Source: none of its own; it reports what the reader finds, which reads the file layout of the implementations (see
/// <see cref="TaskDataSet.SetPointFile"/>). A file that several point lists name is read, and reported, for each.
/// </remarks>
internal sealed class PointFileRule : ISemanticRule
{
    public async Task CheckAsync(SemanticContext context, CancellationToken cancellationToken)
    {
        foreach (var points in ListsNotRead(context.TaskData).Where(l => l.Any(p => p.IsPointFile)).ToList())
        {
            cancellationToken.ThrowIfCancellationRequested();
            _ = await context.ReadPointsAsync(points, cancellationToken).ConfigureAwait(false);
        }
    }

    // The point lists of line strings other than a polygon's rings, and of partfields.
    private static IEnumerable<IsoList<IsoPoint>> ListsNotRead(IsoTaskData taskData)
    {
        foreach (var element in taskData.GetDescendantElements())
        {
            if (element is IsoLineString lineString && !PolygonAreaRule.IsRing(lineString))
            {
                yield return lineString.Points;
            }
            else if (element is IsoPartfield partfield)
            {
                yield return partfield.Points;
            }
        }
    }
}
