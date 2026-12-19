using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using AgriSharp.IsoXml.Internal;
using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Model;

/// <summary>
/// The base class of all ISOXML element classes. Most members that are visible here are implemented
/// by the serializer generator from the <c>[IsoElement]</c>, <c>[IsoAttr]</c> and <c>[IsoChild]</c>
/// attributes on the hand-written model classes.
/// </summary>
/// <remarks>
/// <para>
/// Optional attributes are nullable properties: <see langword="null"/> means the attribute is absent.
/// Required attributes are non-nullable, except those a point may write empty for its binary point file (its type,
/// latitude and longitude), which are <see langword="null"/> when empty, missing or invalid. If a file lacks another
/// required attribute or holds an invalid value, the property keeps its default value (<c>0</c>, <c>""</c>, an
/// undefined enumeration value, or the start of the year 1 for a date and time). Either way a diagnostic is reported,
/// and the attribute is written back as it was read. On an element created in code, required attributes count as
/// missing until they are set, and saving reports them.
/// </para>
/// <para>
/// IDs and references are always nullable: a new element has no ID until it is given one, and there is no empty
/// reference.
/// </para>
/// <para>
/// A setter throws for a value that XML cannot express at all: <see cref="ArgumentOutOfRangeException"/> for NaN or an
/// infinite number, <see cref="ArgumentException"/> for the ID of another element type, text with a character that XML
/// 1.0 cannot hold, a duration that is not a whole number of the file's unit (or is negative where the file cannot hold
/// that), and a GPS date that is not a UTC date without time of day. A value that the schema only restricts (a range, a
/// length, the version) is accepted, and saving reports it.
/// </para>
/// </remarks>
public abstract class IsoElement
{
    // Text of attribute values that the typed property cannot reproduce exactly: invalid values
    // and valid values written in a non-canonical form, e.g. "007". An entry is removed as soon as the
    // property is set, so an entry always describes the value as it was read. Allocated only when needed.
    private Dictionary<string, string>? _rawValues;

    // Of the raw values, those that are not a valid value of their attribute, with the type expected, as reading
    // described it; writing reports them again. Removed with the raw value.
    private Dictionary<string, string>? _invalidTypes;

    // Attributes the model does not define (proprietary content, namespace declarations).
    private List<UnknownAttribute>? _unknownAttributes;

    // The order of the children as read: the element code of each known child (a "slot"), or an
    // XElement for an unknown child. Slots are filled from the child lists in list order when writing,
    // so reordering a list is respected while the interleaving of different lists is kept.
    private List<object>? _childOrder;

    // Unknown elements added through the API; written after all other children.
    private List<XElement>? _addedUnknownElements;

    private protected IsoElement()
    {
    }

    /// <summary>The element this element is attached to, or <see langword="null"/> if it is not attached.</summary>
    public IsoElement? Parent { get; internal set; }

    /// <summary>
    /// Whether this element lies inside another one: <paramref name="ancestor"/> is its <see cref="Parent"/>, or the
    /// parent of that, and so on; e.g. <c>deviceElement.IsDescendantOf(device)</c>. An element is not a descendant of
    /// itself. To ask whether an element is still part of a set, use <see cref="TaskDataSet.Contains"/>.
    /// </summary>
    /// <param name="ancestor">The element that may hold this one.</param>
    /// <returns><see langword="true"/> if <paramref name="ancestor"/> holds this element, directly or further up.</returns>
    public bool IsDescendantOf(IsoElement ancestor)
    {
        Guard.NotNull(ancestor);
        for (var current = Parent; current is not null; current = current.Parent)
        {
            if (ReferenceEquals(current, ancestor))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The element's code: its XML name in the standard, e.g. <c>TSK</c> for a task, <c>PNT</c> for a point and
    /// <c>ISO11783_TaskData</c> for the root, as element paths
    /// (<see cref="Diagnostics.DiagnosticLocation.ElementPath"/>) and messages use it.
    /// </summary>
    public string ElementCode => ElementCodeCore;

    /// <summary>The XML name of the element, e.g. <c>TSK</c>; generated for each element type.</summary>
    internal abstract string ElementCodeCore { get; }

    /// <summary>The first version in which the element exists.</summary>
    internal abstract IsoVersion ElementSince { get; }

    /// <summary>
    /// One bit per required, non-nullable attribute: set when the property holds a real value, clear when the
    /// value was missing or invalid in the file, or has not been set on an element created in code.
    /// The bit numbers are assigned by the generator.
    /// </summary>
    internal uint PresenceMask { get; set; }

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

    // ---- Unknown content ----------------------------------------------------------------------

    /// <summary>
    /// Returns the attributes of this element that the standard does not define, e.g. proprietary
    /// vendor attributes. Namespace declarations are not included.
    /// </summary>
    public IReadOnlyDictionary<XName, string> GetUnknownAttributes()
    {
        var result = new Dictionary<XName, string>();
        if (_unknownAttributes is not null)
        {
            foreach (var attribute in _unknownAttributes)
            {
                if (!attribute.IsNamespaceDeclaration)
                {
                    result[attribute.Name] = attribute.Value;
                }
            }
        }

        return result;
    }

    /// <summary>Adds an attribute that the standard does not define, or changes its value.</summary>
    /// <exception cref="ArgumentException">
    /// <paramref name="name"/> is an attribute the standard defines for this element (use the property instead),
    /// or a namespace declaration; or the namespace or <paramref name="value"/> contains a character that XML cannot
    /// hold.
    /// </exception>
    public void SetUnknownAttribute(XName name, string value)
    {
        Guard.NotNull(name);
        Guard.NotNull(value);
        if (!ValueFormat.IsXmlText(name.NamespaceName))
        {
            throw new ArgumentException("The namespace contains a character that XML cannot hold.", nameof(name));
        }

        if (!ValueFormat.IsXmlText(value))
        {
            throw new ArgumentException("The value contains a character that XML cannot hold.", nameof(value));
        }

        if (string.Equals(name.NamespaceName, UnknownAttribute.XmlnsNamespace, StringComparison.Ordinal))
        {
            throw new ArgumentException("Namespace declarations cannot be set as attributes.", nameof(name));
        }

        if (name.Namespace == XNamespace.None && IsKnownAttribute(name.LocalName))
        {
            throw new ArgumentException(
                $"Attribute '{name.LocalName}' is defined by the standard for {ElementCode}; set it through its property.",
                nameof(name));
        }

        _unknownAttributes ??= [];
        var index = _unknownAttributes.FindIndex(a => a.Name == name);
        if (index >= 0)
        {
            _unknownAttributes[index] = _unknownAttributes[index] with { Value = value };
        }
        else
        {
            _unknownAttributes.Add(new UnknownAttribute(string.Empty, name.LocalName, name.NamespaceName, value));
        }
    }

    /// <summary>Removes an attribute that the standard does not define. Returns whether it existed.</summary>
    public bool RemoveUnknownAttribute(XName name)
    {
        Guard.NotNull(name);
        return _unknownAttributes is not null
            && _unknownAttributes.RemoveAll(a => !a.IsNamespaceDeclaration && a.Name == name) > 0;
    }

    /// <summary>
    /// Returns copies of the child elements that the standard does not define here, e.g. proprietary
    /// vendor elements, in document order. Changing the copies does not change this element.
    /// </summary>
    public IReadOnlyList<XElement> GetUnknownElements()
    {
        var result = new List<XElement>();
        if (_childOrder is not null)
        {
            foreach (var entry in _childOrder)
            {
                if (entry is XElement unknown)
                {
                    result.Add(new XElement(unknown));
                }
            }
        }

        if (_addedUnknownElements is not null)
        {
            foreach (var added in _addedUnknownElements)
            {
                result.Add(new XElement(added));
            }
        }

        return result;
    }

    /// <summary>
    /// Adds a copy of <paramref name="element"/> as a child that the standard does not define. It is written
    /// after all other children.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// The element name is a child element the standard defines here, or the element contains a character that XML
    /// cannot hold.
    /// </exception>
    public void AddUnknownElement(XElement element)
    {
        Guard.NotNull(element);
        if (!HoldsOnlyXmlText(element))
        {
            throw new ArgumentException("The element contains a character that XML cannot hold.", nameof(element));
        }

        if (IsKnownChildCode(element.Name.LocalName))
        {
            throw new ArgumentException(
                $"Element '{element.Name.LocalName}' is defined by the standard as a child of {ElementCode}; add it through its list.",
                nameof(element));
        }

        (_addedUnknownElements ??= []).Add(new XElement(element));
    }

    private static bool HoldsOnlyXmlText(XElement element) =>
        element.DescendantsAndSelf().All(e => ValueFormat.IsXmlText(e.Name.NamespaceName))
        && element.DescendantsAndSelf().SelectMany(e => e.Attributes()).All(a => ValueFormat.IsXmlText(a.Name.NamespaceName) && ValueFormat.IsXmlText(a.Value))
        && element.DescendantNodes().All(n => n switch
        {
            XText text => ValueFormat.IsXmlText(text.Value),
            XComment comment => ValueFormat.IsXmlText(comment.Value),
            XProcessingInstruction instruction => ValueFormat.IsXmlText(instruction.Data),
            _ => true,
        });

    /// <summary>Removes the unknown child elements that match <paramref name="predicate"/>. Returns how many were removed.</summary>
    public int RemoveUnknownElements(Func<XElement, bool> predicate)
    {
        Guard.NotNull(predicate);
        var removed = 0;
        if (_childOrder is not null)
        {
            removed += _childOrder.RemoveAll(entry => entry is XElement unknown && predicate(unknown));
        }

        if (_addedUnknownElements is not null)
        {
            removed += _addedUnknownElements.RemoveAll(e => predicate(e));
        }

        return removed;
    }

    // ---- Implemented by the generator -------------------------------------------------------

    internal abstract bool ReadAttribute(string name, string value, ReadContext context);

    /// <summary>Reports required attributes that were neither present nor invalid in the file.</summary>
    internal abstract void ReportMissingRequiredAttributes(ReadContext context);

    internal abstract void WriteAttributes(XmlWriter writer, WriteContext context);

    internal abstract bool IsKnownAttribute(string name);

    internal abstract bool IsKnownChildCode(string code);

    internal abstract IsoElement? CreateChildElement(string code);

    internal abstract void AttachChild(IsoElement child);

    /// <summary>All known children, in canonical order (the order of the child properties).</summary>
    internal abstract IEnumerable<IsoElement> GetChildElements();

    /// <summary>All known descendants, depth first, each before its children.</summary>
    internal IEnumerable<IsoElement> GetDescendantElements()
    {
        foreach (var child in GetChildElements())
        {
            yield return child;
            foreach (var descendant in child.GetDescendantElements())
            {
                yield return descendant;
            }
        }
    }

    internal abstract void VisitReferences(IReferenceVisitor visitor);

    /// <summary>Reports values and child counts that the schema's restrictions do not allow.</summary>
    internal abstract void CheckStructure(IStructureReporter report);

    /// <summary>
    /// How messages name an attribute: the C# name, then the standard's code, e.g. <c>IsoTask.Status (TSK.G)</c>; the
    /// code alone for an attribute the model does not define.
    /// </summary>
    internal string AttributeName(string attribute) => DescribeAttribute(attribute) ?? ElementCode + "." + attribute;

    /// <summary>The name of a defined attribute (see <see cref="AttributeName"/>), or <see langword="null"/>.</summary>
    internal abstract string? DescribeAttribute(string attribute);

    /// <summary>Removes a child element from the list that holds it; whether it was a child.</summary>
    internal abstract bool RemoveChild(IsoElement child);

    /// <summary>Reports what converting to another version changes in the attributes and child counts.</summary>
    internal abstract void PlanConversion(Conversion.IConversionReporter conversion);

    internal abstract IsoElement CreateEmpty();

    internal abstract void CopyAttributesTo(IsoElement target);

    /// <summary>The text written for a reference to this element, or <see langword="null"/> if it has no ID.</summary>
    internal virtual string? FormatIdForReference(bool preserve) => null;

    /// <summary>The value of the element's ID attribute, or <see langword="null"/> if it has none or no value.</summary>
    internal virtual IsoId? ReferenceId => null;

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
        _invalidTypes?.Remove(attribute);
    }

    /// <summary>Keeps the text of a value that is not valid for its attribute, and the type it should have.</summary>
    internal void SetInvalidValue(string attribute, string raw, string typeName)
    {
        SetRawValue(attribute, raw);
        (_invalidTypes ??= new Dictionary<string, string>(StringComparer.Ordinal))[attribute] = typeName;
    }

    /// <summary>
    /// The type expected for an attribute whose kept text is not a valid value, or <see langword="null"/> if its text
    /// is valid or none is kept.
    /// </summary>
    internal string? InvalidValueType(string attribute) =>
        _invalidTypes is not null && _invalidTypes.TryGetValue(attribute, out var type) ? type : null;

    /// <summary>Returns a function that puts the raw values back as they are now, e.g. to undo a change of the model.</summary>
    internal Action RememberRawValues()
    {
        var saved = _rawValues is null ? null : new Dictionary<string, string>(_rawValues, StringComparer.Ordinal);
        var invalid = _invalidTypes is null
            ? null
            : new Dictionary<string, string>(_invalidTypes, StringComparer.Ordinal);
        return () =>
        {
            _rawValues = saved is null ? null : new Dictionary<string, string>(saved, StringComparer.Ordinal);
            _invalidTypes = invalid is null ? null : new Dictionary<string, string>(invalid, StringComparer.Ordinal);
        };
    }

    internal IReadOnlyList<UnknownAttribute> UnknownAttributes => (IReadOnlyList<UnknownAttribute>?)_unknownAttributes ?? Array.Empty<UnknownAttribute>();

    internal void AddUnknownAttribute(UnknownAttribute attribute)
    {
        (_unknownAttributes ??= []).Add(attribute);
    }

    internal IReadOnlyList<object>? ChildOrder => _childOrder;

    internal IReadOnlyList<XElement> AddedUnknownElements => (IReadOnlyList<XElement>?)_addedUnknownElements ?? Array.Empty<XElement>();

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
        clone.PresenceMask = PresenceMask;
        if (_rawValues is not null)
        {
            clone._rawValues = new Dictionary<string, string>(_rawValues, StringComparer.Ordinal);
        }

        if (_invalidTypes is not null)
        {
            clone._invalidTypes = new Dictionary<string, string>(_invalidTypes, StringComparer.Ordinal);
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

        if (_addedUnknownElements is not null)
        {
            clone._addedUnknownElements = _addedUnknownElements.ConvertAll(e => new XElement(e));
        }

        return clone;
    }

    private sealed class CloneReferenceRemapper(Dictionary<IsoElement, IsoElement> map) : IReferenceVisitor
    {
        public Ref<T>? Visit<T>(IsoElement owner, string attribute, Ref<T>? reference)
            where T : IsoElement
        {
            return reference?.Target is { } target && map.TryGetValue(target, out var copy)
                ? Ref.To((T)copy)
                : reference;
        }
    }
}
