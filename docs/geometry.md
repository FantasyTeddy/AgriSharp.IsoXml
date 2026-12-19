# Geometry

A partfield (`IsoPartfield`) holds its geometry as polygons (`IsoPolygon`, `PLN`), line strings (`IsoLineString`,
`LSG`) and points (`IsoPoint`, `PNT`). A polygon's type says what it is: the field boundary, a treatment zone, an
obstacle, water and so on. Each polygon has line strings, and a line string's type says whether it is an outer ring
(`PolygonExterior`), a hole (`PolygonInterior`) or a line such as a tram line or a fence. Coordinates are latitude and
longitude in degrees (WGS 84). The reading and measuring types are in the `AgriSharp.IsoXml.Geometry` namespace.

In version 4, a point can name a binary point file (`PNT` with a file name) that holds many points. The model then
has one `IsoPoint` element for the whole file, so read points with the methods below: they give the points of such a
file in its place.

## The area of a field

`ReadRegionAsync` reads the rings of a partfield's polygons of type `PartfieldBoundary`: the outer rings in
`Exteriors`, the holes in `Interiors`. Other polygons (obstacles, water and so on) and other line strings are not part
of the region. `GeoMeasure.Area` measures the region in square metres, on the WGS 84 ellipsoid:

```csharp
var region = await set.ReadRegionAsync(partfield);
var area = GeoMeasure.Area(region);   // outer rings less holes, in square metres
```

The standard does not say how a partfield's stated area (`IsoPartfield.Area`) is computed or in which unit. The
exports of farm management and machine software we know state it in square metres, as `GeoMeasure.Area` computes it,
within 0.1 %. `ValidateAsync` reports a stated area that differs by more than 1 % (ISOX3004) and one of 0 (ISOX3005).
`GeoMeasure.Length` measures a line in metres, e.g. to compare with a line string's stated `Length`.

## Metres and degrees

Positions are in degrees of WGS 84, and so is a grid's cell size, so the same size is a different distance at another
latitude, and away from the equator one degree east is shorter than one degree north.
`GeoMeasure.MetresPerDegreeNorth` and `MetresPerDegreeEast` give the metres of one degree at a latitude, on the
WGS 84 ellipsoid:

```csharp
var latitude = 47.5;
var cellHeight = grid.CellNorthSize * GeoMeasure.MetresPerDegreeNorth(latitude);   // a grid's cells in metres
var cellWidth = grid.CellEastSize * GeoMeasure.MetresPerDegreeEast(latitude);
var northSize = 10 / GeoMeasure.MetresPerDegreeNorth(latitude);   // cells of 10 m: about 0.0000899°
var eastSize = 10 / GeoMeasure.MetresPerDegreeEast(latitude);     // about 0.0001327°
```

A degree east shortens towards the poles: at 50° by about 0.2 % for every 10 km north. Use the latitude of the middle
of what is measured, e.g. of a grid's or a field's area.

A region's `GetBounds` gives the box around its outer rings as a `GeoBounds` (south, west, north and east in degrees),
or `null` if it has none, e.g. to lay a grid over a field (see [Laying out a grid](grids.md#laying-out-a-grid)). The
box runs from the smallest to the largest longitude, so that of a field across the 180th meridian spans the other way
round the earth, and `SetLayout` refuses it.

## Rings and holes

A region gives its outer rings and its holes as two lists, because a hole is not always written in the polygon of
its outer ring: some exports write it in another polygon of the partfield. `GeoMeasure.Area(region)` subtracts every
hole, also one that lies outside every outer ring, and counts overlapping outer rings twice.

To draw a field, match each hole to the smallest outer ring it lies in, for example by its first position. A hole
that touches its outer ring at that position may be missed; test another of its positions then. The function below
treats the degrees as a plane, which is close enough for a field, but not for a ring across the 180th meridian:

```csharp
var holesOf = region.Exteriors.ToDictionary(ring => ring, _ => new List<PointList>());
var outside = new List<PointList>();   // holes that lie in no outer ring
foreach (var hole in region.Interiors.Where(h => GeoMeasure.Area(h) > 0))
{
    var outer = region.Exteriors   // the smallest ring around it, e.g. an island in a hole
        .Where(ring => GeoMeasure.Area(ring) > 0 && Contains(ring, hole[0]))
        .OrderBy(ring => GeoMeasure.Area(ring))
        .FirstOrDefault();
    if (outer is null)
    {
        outside.Add(hole);
    }
    else
    {
        holesOf[outer].Add(hole);
    }
}

// Whether a position lies in a ring: a line from it to the east crosses the ring's edges an odd number of times.
static bool Contains(PointList ring, PointRecord position)
{
    var inside = false;
    for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
    {
        var (a, b) = (ring[i], ring[j]);
        if ((a.Latitude > position.Latitude) != (b.Latitude > position.Latitude)
            && position.Longitude < a.Longitude
                + ((position.Latitude - a.Latitude) * (b.Longitude - a.Longitude) / (b.Latitude - a.Latitude)))
        {
            inside = !inside;
        }
    }

    return inside;
}
```

## Rings that enclose no area

A ring keeps the points that could be read. A point without a readable position (ISOX1007) or of a point file whose
layout is unknown (ISOX1008) is left out, and a ring of fewer than three different positions is kept, though it encloses
no area (ISOX3003); all are in the region's `Diagnostics`. To tell whether a ring encloses an area, for example to fill
it or draw it as a line, test `GeoMeasure.Area(ring) > 0`: the area is 0 for a ring of fewer than three different
positions. Counting its points is not enough, as a ring may repeat a position.

`PointList.SourceOf(index)` gives the `IsoPoint` element a position was read from, e.g. to select it in the model.

## Other geometry

`ReadPointsAsync` reads the points of any line string, and those a partfield holds itself, in order and with the
points of binary point files in their place. A boundary polygon may also hold line strings other than rings, which
the region leaves out:

```csharp
foreach (var polygon in partfield.Polygons)
{
    var boundary = polygon.Type == IsoPolygonType.PartfieldBoundary;
    foreach (var lineString in polygon.LineStrings.Where(l => !boundary
        || l.Type is not (IsoLineStringType.PolygonExterior or IsoLineStringType.PolygonInterior)))
    {
        var points = await set.ReadPointsAsync(lineString.Points);   // e.g. the ring of an obstacle
    }
}

var lines = partfield.LineStrings;                                 // e.g. tram lines and fences
var patterns = partfield.GuidanceGroups.SelectMany(g => g.Patterns).SelectMany(p => p.LineStrings);
var guidanceBoundaries = partfield.GuidanceGroups
    .SelectMany(g => g.Polygons.Concat(g.Patterns.SelectMany(p => p.Polygons)));
var flags = await set.ReadPointsAsync(partfield.Points);           // points of the partfield, e.g. flags
```

Guidance groups and their patterns exist since version 4. Each may have a polygon that the schema notes as
"BoundaryPolygon"; read its line strings with `ReadPointsAsync` too.

A point list's `Diagnostics` name the points that were left out and the problems found in point files.

## Writing geometry

Build polygons, line strings and points in the model as any other element (see
[Getting started](getting-started.md)). In version 4, `SetPointFile` stores many points as a binary point file of one
point element; `ReadPointFileAsync` reads such a file back exactly as it is stored. `ValidateAsync` checks the rings
and the stated areas (ISOX3003 to ISOX3005), and reads every binary point file, of rings and of other line strings and
points alike, reporting what reading finds (e.g. ISOX5028).

`SetPointFile` replaces only the point's own file: the one it named when the set was loaded or it was last stored,
also after the point was removed. It refuses another point's file, and a file of the set the point does not own, as
after renaming it; remove such a file with `set.Files.Remove` first.
