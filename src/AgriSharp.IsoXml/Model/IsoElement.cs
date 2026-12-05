using System;
using System.Collections.Generic;
using System.Xml;
using System.Xml.Linq;
using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>
/// The base class of all ISOXML element classes. Most members that are visible here are implemented
/// by the serializer generator from the <c>[IsoElement]</c>, <c>[IsoAttr]</c> and <c>[IsoChild]</c>
/// attributes on the hand-written model classes.
/// </summary>
public abstract class IsoElement
{
    // Text of attribute values that the typed property cannot reproduce exactly: invalid values
    // and valid values written in a non-canonical form, e.g. "007". An entry is removed as soon as the
    // property is set, so an entry always describes the value as it was read. Allocated only when needed.
    private Dictionary<string, string>? _rawValues;

    // Attributes the model does not define (proprietary content, namespace declarations).
    private List<UnknownAttribute>? _unknownAttributes;

    // The order of the children as read: the element code of each known child (a "slot"), or an
    // XElement for an unknown child. Slots are filled from the child lists in list order when writing,
    // so reordering a list is respected while the interleaving of different lists is kept.
    private List<object>? _childOrder;

    private protected IsoElement()
    {
    }

    /// <summary>The element this element is attached to, or <see langword="null"/> if it is not attached.</summary>
    public IsoElement? Parent { get; internal set; }

    /// <summary>The XML name of the element, e.g. <c>TSK</c>.</summary>
    internal abstract string ElementCode { get; }

    /// <summary>The first version in which the element exists.</summary>
    internal abstract IsoVersion ElementSince { get; }

    /// <summary>Creates a deep copy of this element and all its children. The copy is not attached.</summary>
    /// <remarks>
    /// References to elements inside the copied subtree are redirected to their copies; references to
    /// elements outside it keep pointing to the original targets. IDs are copied unchanged.
    /// </remarks>
    public IsoElement DeepClone()
    {
        var map = new Dictionary<IsoElement, IsoElement>();
        var clone = CloneTree(map);
        var remapper = new CloneReferenceRemapper(map);
        foreach (var copy in map.Values)
        {
            copy.VisitReferences(remapper);
        }

        return clone;
    }

    // ---- Implemented by the generator -------------------------------------------------------

    internal abstract bool ReadAttribute(string name, string value, ReadContext context);

    internal abstract void WriteAttributes(XmlWriter writer, WriteContext context);

    internal abstract IsoElement? CreateChildElement(string code);

    internal abstract void AttachChild(IsoElement child);

    /// <summary>All known children, in canonical order (the order of the child properties).</summary>
    internal abstract IEnumerable<IsoElement> GetChildElements();

    internal abstract void VisitReferences(IReferenceVisitor visitor);

    internal abstract IsoElement CreateEmpty();

    internal abstract void CopyAttributesTo(IsoElement target);

    /// <summary>The text written for a reference to this element, or <see langword="null"/> if it has no ID.</summary>
    internal virtual string? FormatIdForReference(bool preserve) => null;

    // ---- State used by the serializer -------------------------------------------------------

    internal string? GetRawValue(string attribute)
    {
        return _rawValues is not null && _rawValues.TryGetValue(attribute, out var raw) ? raw : null;
    }

    internal void SetRawValue(string attribute, string raw)
    {
        (_rawValues ??= new Dictionary<string, string>(StringComparer.Ordinal))[attribute] = raw;
    }

    internal void ClearRawValue(string attribute)
    {
        _rawValues?.Remove(attribute);
    }

    internal IReadOnlyList<UnknownAttribute> UnknownAttributes => (IReadOnlyList<UnknownAttribute>?)_unknownAttributes ?? Array.Empty<UnknownAttribute>();

    internal void AddUnknownAttribute(UnknownAttribute attribute)
    {
        (_unknownAttributes ??= []).Add(attribute);
    }

    internal IReadOnlyList<object>? ChildOrder => _childOrder;

    internal void RecordChildSlot(string code)
    {
        (_childOrder ??= []).Add(code);
    }

    internal void AddUnknownChild(XElement element)
    {
        (_childOrder ??= []).Add(element);
    }

    private IsoElement CloneTree(Dictionary<IsoElement, IsoElement> map)
    {
        var clone = CreateEmpty();
        map.Add(this, clone);
        CopyAttributesTo(clone);
        if (_rawValues is not null)
        {
            clone._rawValues = new Dictionary<string, string>(_rawValues, StringComparer.Ordinal);
        }

        if (_unknownAttributes is not null)
        {
            clone._unknownAttributes = [.. _unknownAttributes];
        }

        foreach (var child in GetChildElements())
        {
            clone.AttachChild(child.CloneTree(map));
        }

        if (_childOrder is not null)
        {
            clone._childOrder = new List<object>(_childOrder.Count);
            foreach (var entry in _childOrder)
            {
                clone._childOrder.Add(entry is XElement unknown ? new XElement(unknown) : entry);
            }
        }

        return clone;
    }

    private sealed class CloneReferenceRemapper(Dictionary<IsoElement, IsoElement> map) : IReferenceVisitor
    {
        public Ref<T>? Visit<T>(IsoElement owner, string attribute, Ref<T>? reference)
            where T : IsoElement, IIsoIdentifiable
        {
            return reference?.Target is { } target && map.TryGetValue(target, out var copy)
                ? Ref.To((T)copy)
                : reference;
        }
    }
}
