using System.Diagnostics.CodeAnalysis;
using AgriSharp.IsoXml.Internal;

namespace AgriSharp.IsoXml.Model;

/// <summary>
/// A typed reference to another element (an ISOXML <c>IDREF</c> attribute). A reference is either
/// <em>resolved</em>, holding the target element, or <em>unresolved</em>, holding only an ID: one read from a file
/// whose target could not be found, or one given with <see cref="Ref.Unresolved{T}(IsoId)"/>.
/// </summary>
/// <remarks>
/// A reference is written with its ID. Saving, and <see cref="TaskDataSet.ValidateAsync"/>, check every reference as it will be
/// written: a resolved reference whose
/// target is not part of the set (removed from it, or from another set) is reported as
/// <see cref="Diagnostics.IsoXmlDiagnostics.ReferenceOutsideSet"/>, and an unresolved one whose ID names no element of
/// the set as <see cref="Diagnostics.IsoXmlDiagnostics.UnresolvedReference"/>. Adding an element with that ID does not
/// resolve the reference in memory, but the saved file names it, and loading it again resolves the reference.
/// </remarks>
/// <typeparam name="T">
/// The type of the referenced element; <see cref="IsoElement"/> for a reference that may be to several element types,
/// such as <see cref="IsoLink.Element"/>.
/// </typeparam>
public sealed class Ref<T>
    where T : IsoElement
{
    private readonly IsoId? _id;

    internal Ref(T target)
    {
        Target = target;
    }

    internal Ref(IsoId id)
    {
        _id = id;
    }

    /// <summary>The referenced element, or <see langword="null"/> if the reference is unresolved.</summary>
    public T? Target { get; }

    /// <summary>
    /// The ID of the referenced element. For a resolved reference this is the target's current ID,
    /// which is <see langword="null"/> while the target has no ID, and always for an element type without an ID attribute.
    /// </summary>
    public IsoId? Id => Target is null ? _id : Target.ReferenceId;

    /// <summary>Whether the reference points to an element.</summary>
    [MemberNotNullWhen(true, nameof(Target))]
    public bool IsResolved => Target is not null;

    /// <summary>Creates a reference to <paramref name="target"/>; <see langword="null"/> stays <see langword="null"/>.</summary>
    /// <remarks>The named alternative is <see cref="Ref.To{T}(T)"/>.</remarks>
    [return: NotNullIfNotNull(nameof(target))]
#pragma warning disable CA2225 // The named alternative lives on the non-generic Ref class (CA1000).
    public static implicit operator Ref<T>?(T? target) => target is null ? null : new Ref<T>(target);
#pragma warning restore CA2225

    /// <summary>Returns the referenced ID.</summary>
    public override string ToString() => Id?.ToString() ?? "(no ID)";
}

/// <summary>Creates <see cref="Ref{T}"/> instances.</summary>
public static class Ref
{
    /// <summary>Creates a reference to <paramref name="target"/>.</summary>
    public static Ref<T> To<T>(T target)
        where T : IsoElement
    {
        Guard.NotNull(target);
        return new Ref<T>(target);
    }

    /// <summary>Creates an unresolved reference that holds only an ID.</summary>
    public static Ref<T> Unresolved<T>(IsoId id)
        where T : IsoElement => new(id);
}
