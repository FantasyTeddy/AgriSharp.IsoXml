using System;
using System.Collections.Generic;
using System.Linq;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Conversion;

/// <summary>
/// What the generated code of an element reports about its attributes and children when the set is converted to
/// another version. Each change is reported with the action that makes it; nothing changes until the plan is applied.
/// </summary>
internal interface IConversionReporter
{
    /// <summary>The version the set is converted to.</summary>
    IsoVersion Target { get; }

    /// <summary>An attribute that the target version does not define has a value; <paramref name="clear"/> removes it.</summary>
    void RemovedAttribute(IsoElement element, string attribute, Action clear);

    /// <summary>
    /// A value that a later version than the target introduced. A set of flags loses the newer flags and becomes
    /// <paramref name="restricted"/> (<paramref name="restrict"/>); any other value (<paramref name="restricted"/> is
    /// <see langword="null"/>) is refused.
    /// </summary>
    void NewerValue(IsoElement element, string attribute, string value, string? restricted, Action restrict);

    /// <summary>A value that the target version no longer defines; it is refused.</summary>
    void RemovedValue(IsoElement element, string attribute, string value);

    /// <summary>A structure label of <paramref name="length"/> bytes, whose length the versions limit differently.</summary>
    void StructureLabel(IsoElement element, string attribute, int length);

    /// <summary>An empty value, which the target version does not allow here; it is refused.</summary>
    void EmptyValue(IsoElement element, string attribute, IsoVersion since);

    /// <summary>A decimal value as it was read, which version 4 limits to <paramref name="fractionDigits"/> fraction digits.</summary>
    void FractionDigits(IsoElement element, string attribute, string raw, int fractionDigits);

    /// <summary>The children of one kind, whose number the target version limits to <paramref name="min"/>..<paramref name="max"/> (-1: any).</summary>
    void ChildCount(IsoElement element, string code, IReadOnlyList<IsoElement> children, int min, int max);
}

/// <summary>The changes and diagnostics of a conversion, collected before anything changes.</summary>
internal sealed class ConversionPlan(IsoVersion target, string taskDataPath, IElementPlacement placement, Func<IsoPoint, int> pointsOf)
    : IConversionReporter
{
    /// <summary>The bytes of a structure label that version 3 requires; version 4 allows 7 to 39.</summary>
    private const int Version3LabelLength = 7;

    private readonly List<Action> _actions = [];

    // Diagnostics and groups of repeated changes, in the order they were first reported.
    private readonly List<object> _entries = [];
    private readonly Dictionary<(DiagnosticDescriptor Descriptor, string Key), Group> _groups = [];
    private bool _refused;

    public IsoVersion Target { get; } = target;

    /// <summary>The diagnostics: errors one per element, other changes once per kind with the number of elements.</summary>
    public IReadOnlyList<Diagnostic> Diagnostics => _entries
        .Select(e => e is Group g ? Diagnostic.Create(g.Descriptor, g.Element, g.Location, g.Count == 1 ? g.Single : g.Plural(g.Count, g.Total)) : (Diagnostic)e)
        .ToList();

    /// <summary>The changes, in the order they are made.</summary>
    public IReadOnlyList<Action> Actions => _actions;

    public bool IsRefused => _refused;

    /// <summary>How many coordinates are rounded to the fraction digits version 4 allows.</summary>
    public int RoundedCount { get; private set; }

    public DiagnosticLocation LocationOf(IsoElement element) => ElementLocation.For(element, taskDataPath, placement);

    public void Add(Action action) => _actions.Add(action);

    public void Report(DiagnosticDescriptor descriptor, DiagnosticLocation location, params object?[] args) =>
        Add(Diagnostic.Create(descriptor, location, args));

    private void Report(DiagnosticDescriptor descriptor, IsoElement? element, DiagnosticLocation location, params object?[] args) =>
        Add(Diagnostic.Create(descriptor, element, location, args));

    public void Add(Diagnostic diagnostic)
    {
        _entries.Add(diagnostic);
        _refused |= diagnostic.Severity == DiagnosticSeverity.Error;
    }

    /// <summary>
    /// Reports a change that may repeat across many elements: once per <paramref name="key"/>, at the first element,
    /// with <paramref name="single"/> for one element and <paramref name="plural"/> (given the number of elements and
    /// the sum of their <paramref name="amount"/>) for more. Only for changes, never for errors: they are reported for
    /// each element.
    /// </summary>
    public void Repeated(DiagnosticDescriptor descriptor, string key, IsoElement element, object?[] single, Func<int, int, object?[]> plural, int amount = 1)
    {
        if (descriptor.DefaultSeverity == DiagnosticSeverity.Error)
        {
            throw new InvalidOperationException("Errors are reported for each element.");
        }

        if (_groups.TryGetValue((descriptor, key), out var group))
        {
            group.Count++;
            group.Total += amount;
            return;
        }

        group = new Group(descriptor, element, LocationOf(element), single, plural) { Total = amount };
        _groups.Add((descriptor, key), group);
        _entries.Add(group);
    }

    /// <summary>Removes an element, with everything it holds.</summary>
    public void RemoveElement(IsoElement element, string what, string? files = null)
    {
        var code = element.ElementCode;
        Repeated(
            IsoXmlDiagnostics.RemovedByConversion,
            "element " + code + (files is null ? string.Empty : " " + files),
            element,
            [what, (int)Target],
            (count, _) => [$"Element {code} ({count} times{(files is null ? string.Empty : $", with its {files}")})", (int)Target]);
        var parent = element.Parent!;
        _actions.Add(() => parent.RemoveChild(element));
    }

    public void RemovedAttribute(IsoElement element, string attribute, Action clear)
    {
        ReportRemovedAttribute(element, attribute);
        _actions.Add(clear);
    }

    /// <summary>Reports an attribute that is removed with the element that holds it.</summary>
    public void ReportRemovedAttribute(IsoElement element, string attribute) =>
        Repeated(
            IsoXmlDiagnostics.RemovedByConversion,
            "attribute " + attribute,
            element,
            [$"Attribute {attribute}{ElementLocation.OfId(element)}", (int)Target],
            (count, _) => [$"Attribute {attribute} of {count} elements", (int)Target]);

    public void NewerValue(IsoElement element, string attribute, string value, string? restricted, Action restrict)
    {
        if (restricted is not null)
        {
            Repeated(
                IsoXmlDiagnostics.ValueChangedByConversion,
                attribute + " " + value,
                element,
                [attribute + ElementLocation.OfId(element), value, (int)Target, restricted],
                (count, _) => [$"{attribute} of {count} elements", value, (int)Target, restricted]);
            _actions.Add(restrict);
            return;
        }

        Report(IsoXmlDiagnostics.ValueNotInTargetVersion, element, LocationOf(element), attribute + ElementLocation.OfId(element), value, (int)Target);
    }

    public void RemovedValue(IsoElement element, string attribute, string value) =>
        Report(IsoXmlDiagnostics.ValueNotInTargetVersion, element, LocationOf(element), attribute + ElementLocation.OfId(element), value, (int)Target);

    public void StructureLabel(IsoElement element, string attribute, int length)
    {
        if (Target < IsoVersion.V4 && length != Version3LabelLength)
        {
            Refuse(element, ConversionRefusal.LabelLength, attribute, length, Version3LabelLength);
        }
    }

    public void EmptyValue(IsoElement element, string attribute, IsoVersion since) =>
        Refuse(element, ConversionRefusal.EmptyValue, attribute, (int)since);

    public void FractionDigits(IsoElement element, string attribute, string raw, int fractionDigits)
    {
        if (Target < IsoVersion.V4 || CountFractionDigits(raw) <= fractionDigits)
        {
            return;
        }

        // The typed value is written instead of the text as it was read: rounded to the digits the attribute allows.
        RoundedCount++;
        _actions.Add(() => element.ClearRawValue(attribute));
    }

    public void ChildCount(IsoElement element, string code, IReadOnlyList<IsoElement> children, int min, int max)
    {
        // A point that names a point file stands for the points the file holds.
        var count = children.Sum(c => c is IsoPoint { IsPointFile: true } point ? pointsOf(point) : 1);
        if (count < min || (max >= 0 && count > max))
        {
            if (max < 0)
            {
                Refuse(element, ConversionRefusal.ChildCountBelowMinimum, count, code, min);
            }
            else if (min == max)
            {
                Refuse(element, ConversionRefusal.ChildCountNotExact, count, code, min);
            }
            else
            {
                Refuse(element, ConversionRefusal.ChildCountOutOfRange, count, code, min, max);
            }
        }
    }

    // The values a refusal names after its reason: {3} to {6}, null where a reason names fewer.
    private const int RefusalDetails = 4;

    /// <summary>Refuses the conversion for something that cannot be converted, with the reason and what it names.</summary>
    public void Refuse(IsoElement element, ConversionRefusal reason, params object?[] details) =>
        Refuse(element, LocationOf(element), ElementLocation.Describe(element), reason, details);

    public void Refuse(IsoElement? element, DiagnosticLocation location, string what, ConversionRefusal reason, params object?[] details) =>
        Report(IsoXmlDiagnostics.CannotBeConverted, element, location, [what, (int)Target, reason, .. details, .. new object?[RefusalDetails - details.Length]]);

    private sealed class Group(DiagnosticDescriptor descriptor, IsoElement element, DiagnosticLocation location, object?[] single, Func<int, int, object?[]> plural)
    {
        public DiagnosticDescriptor Descriptor { get; } = descriptor;

        /// <summary>The first element, which <see cref="Location"/> names.</summary>
        public IsoElement Element { get; } = element;

        public DiagnosticLocation Location { get; } = location;

        public object?[] Single { get; } = single;

        public Func<int, int, object?[]> Plural { get; } = plural;

        public int Count { get; set; } = 1;

        public int Total { get; set; }
    }

    private static int CountFractionDigits(string text)
    {
        var parts = text.Trim().Split('.');
        return parts.Length == 2 ? parts[1].Length : 0;
    }
}
