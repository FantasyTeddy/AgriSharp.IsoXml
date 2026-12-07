namespace AgriSharp.IsoXml.Model;

/// <summary>
/// An ISOXML element that has an ID and can therefore be referenced. For most elements the ID is attribute <c>A</c> and
/// required; points, polygons and line strings have an optional ID, from version 4 (<c>PNT.G</c>, <c>PLN.E</c>,
/// <c>LSG.F</c>).
/// </summary>
public interface IIsoIdentifiable
{
    /// <summary>
    /// The ID of the element, or <see langword="null"/> if it has none, e.g. a new element that has not been given one
    /// yet. IDs are not assigned automatically: saving an element whose ID is required without one reports it, as a
    /// required attribute that has no value.
    /// </summary>
    IsoId? Id { get; set; }
}
