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

    public IsoVersion Target { get; } = target;

    public List<Diagnostic> Diagnostics { get; } = [];

    /// <summary>The changes, in the order they are made.</summary>
    public IReadOnlyList<Action> Actions => _actions;

    public bool IsRefused => Diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error);

    /// <summary>How many coordinates are rounded to the fraction digits version 4 allows.</summary>
    public int RoundedCount { get; private set; }

    public DiagnosticLocation LocationOf(IsoElement element) => ElementLocation.For(element, taskDataPath, placement);

    public void Add(Action action) => _actions.Add(action);

    public void Report(DiagnosticDescriptor descriptor, DiagnosticLocation location, params object?[] args) =>
        Diagnostics.Add(Diagnostic.Create(descriptor, location, args));

    /// <summary>Removes an element, with everything it holds.</summary>
    public void RemoveElement(IsoElement element, string what)
    {
        Report(IsoXmlDiagnostics.RemovedByConversion, LocationOf(element), what, (int)Target);
        var parent = element.Parent!;
        _actions.Add(() => parent.RemoveChild(element));
    }

    public void RemovedAttribute(IsoElement element, string attribute, Action clear)
    {
        Report(IsoXmlDiagnostics.RemovedByConversion, LocationOf(element), $"Attribute {attribute} of {ElementLocation.Describe(element)}", (int)Target);
        _actions.Add(clear);
    }

    public void NewerValue(IsoElement element, string attribute, string value, string? restricted, Action restrict)
    {
        if (restricted is not null)
        {
            Report(IsoXmlDiagnostics.ValueChangedByConversion, LocationOf(element), attribute, ElementLocation.Describe(element), value, (int)Target, restricted);
            _actions.Add(restrict);
            return;
        }

        Report(IsoXmlDiagnostics.ValueNotInTargetVersion, LocationOf(element), attribute, ElementLocation.Describe(element), value, (int)Target);
    }

    public void RemovedValue(IsoElement element, string attribute, string value) =>
        Report(IsoXmlDiagnostics.ValueNotInTargetVersion, LocationOf(element), attribute, ElementLocation.Describe(element), value, (int)Target);

    public void StructureLabel(IsoElement element, string attribute, int length)
    {
        if (Target < IsoVersion.V4 && length != Version3LabelLength)
        {
            Refuse(element, $"its structure label ({attribute}) has {length} bytes; version 3 allows exactly {Version3LabelLength}");
        }
    }

    public void EmptyValue(IsoElement element, string attribute, IsoVersion since) =>
        Refuse(element, $"{attribute} is empty, which version {(int)since} allows only for a value held in a binary point file");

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
            var allowed = max < 0 ? $"at least {min}" : min == max ? $"exactly {min}" : $"{min} to {max}";
            Refuse(element, $"it has {count} {code} elements; version {(int)Target} allows {allowed}");
        }
    }

    /// <summary>Refuses the conversion for something that cannot be converted, with the reason.</summary>
    public void Refuse(IsoElement element, string reason) => Refuse(LocationOf(element), ElementLocation.Describe(element), reason);

    public void Refuse(DiagnosticLocation location, string what, string reason) =>
        Report(IsoXmlDiagnostics.CannotBeConverted, location, what, (int)Target, reason);

    private static int CountFractionDigits(string text)
    {
        var parts = text.Trim().Split('.');
        return parts.Length == 2 ? parts[1].Length : 0;
    }
}
