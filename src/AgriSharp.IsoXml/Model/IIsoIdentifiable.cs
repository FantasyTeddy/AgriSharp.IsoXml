namespace AgriSharp.IsoXml.Model;

/// <summary>An ISOXML element that has an ID (attribute <c>A</c>) and can therefore be referenced.</summary>
public interface IIsoIdentifiable
{
    /// <summary>
    /// The ID of the element, or <see langword="null"/> for a new element that has not been given one yet.
    /// Missing IDs are assigned when the document is saved.
    /// </summary>
    IsoId? Id { get; set; }
}
