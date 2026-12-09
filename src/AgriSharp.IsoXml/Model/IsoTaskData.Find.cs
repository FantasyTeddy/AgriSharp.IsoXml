namespace AgriSharp.IsoXml.Model;

public sealed partial class IsoTaskData
{
    /// <summary>
    /// The element with the ID <paramref name="id"/>, at any depth and including the elements read from external files;
    /// <see langword="null"/> if no element has it. Elements of the link list (<c>set.LinkList</c>) and unknown
    /// content are not searched, and an element whose ID could not be read has no ID to find.
    /// </summary>
    /// <remarks>
    /// IDs compare as <see cref="IsoId"/> values, by type code and number, so <c>CTR01</c> finds an element whose ID was
    /// read as <c>CTR1</c>; unlike references, the spelling of the ID is not considered. If several elements have the ID
    /// (reported as ISOX2002), the first found is returned, searching the model's lists depth first. Each call walks the
    /// model, so its time grows with the size of the set. To look up many top-level elements, build a dictionary once
    /// from their list, such as <see cref="Partfields"/>, and build it again after changing the set.
    /// </remarks>
    /// <param name="id">The ID, e.g. from a reference or from <see cref="Diagnostics.DiagnosticLocation.ElementId"/>.</param>
    public IsoElement? Find(IsoId id)
    {
        foreach (var element in GetDescendantElements())
        {
            if (element.ReferenceId == id)
            {
                return element;
            }
        }

        return null;
    }

    /// <summary>
    /// The element with the ID <paramref name="id"/>, as <see cref="Find(IsoId)"/> finds it, if it is a
    /// <typeparamref name="T"/>; otherwise <see langword="null"/>.
    /// </summary>
    /// <typeparam name="T">The element type, e.g. <see cref="IsoCustomer"/>.</typeparam>
    /// <param name="id">The ID.</param>
    public T? Find<T>(IsoId id)
        where T : IsoElement => Find(id) as T;
}
