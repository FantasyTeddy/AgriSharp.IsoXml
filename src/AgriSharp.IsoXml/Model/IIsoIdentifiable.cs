namespace AgriSharp.IsoXml.Model;

/// <summary>An ISOXML element that has an ID (attribute <c>A</c>) and can therefore be referenced.</summary>
public interface IIsoIdentifiable
{
    /// <summary>
    /// The ID of the element, or <see langword="null"/> for a new element that has not been given one yet.
    /// IDs are not assigned automatically: saving an element without one reports it, as a required attribute that has no
    /// value.
    /// </summary>
    IsoId? Id { get; set; }
}
