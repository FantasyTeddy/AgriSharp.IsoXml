namespace AgriSharp.IsoXml.Geometry;

/// <summary>
/// A box of latitudes and longitudes in degrees (WGS 84): its southern and northern edge and its western and eastern
/// edge; e.g. a field's extent from <see cref="GeoRegion.GetBounds"/>, the area of a grid cell from
/// <see cref="Grids.GridCells.GetBounds"/>, or the area for <see cref="Model.IsoGrid.SetLayout(GeoBounds, double)"/>.
/// </summary>
/// <param name="South">The southern edge (latitude).</param>
/// <param name="West">The western edge (longitude).</param>
/// <param name="North">The northern edge (latitude).</param>
/// <param name="East">The eastern edge (longitude).</param>
public readonly record struct GeoBounds(double South, double West, double North, double East);
