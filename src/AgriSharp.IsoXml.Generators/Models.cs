using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace AgriSharp.IsoXml.Generators;

// The generator's intermediate models. They hold only strings and values (no symbols or syntax),
// so the incremental pipeline can compare them and skip regeneration when nothing changed.

internal enum AttrKind
{
    String,
    Byte,
    UInt16,
    Int32,
    UInt32,
    Int64,
    UInt64,
    Double,
    Id,
    Ref,
    Enum,
    Ddi,
    Name,
    StructureLabel,
    LocalizationLabel,
    DateTime,
    Duration,
    GpsDate,
}

internal sealed record ElementModel(
    string Namespace,
    string ClassName,
    string Code,
    int Since,
    EquatableArray<AttrModel> Attributes,
    EquatableArray<ChildModel> Children,
    EquatableArray<EnumModel> Enums,
    EquatableArray<DiagnosticInfo> Diagnostics);

internal sealed record AttrModel(
    string PropertyName,
    string FieldName,
    string XmlName,
    AttrKind Kind,
    string PropertyType,
    string? TargetType,
    string? Converter,
    bool Required,
    int Since,
    string Accessibility,
    string? SetterAccessibility,
    bool HasSetter,
    bool NonNullable,
    int Bit,
    int FractionDigits,
    int EmptySince,
    int TimeUnit,
    bool Signed,
    int MaxLength,
    double Min,
    double Max,
    string? Pattern,
    bool CollapseWhiteSpace)
{
    /// <summary>The presence bit as a C# expression, e.g. <c>1u &lt;&lt; 2</c>; only for non-nullable attributes.</summary>
    public string Mask => "(1u << " + Bit.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")";
}

internal sealed record ChildModel(
    string PropertyName,
    string FieldName,
    string ElementType,
    string Code,
    string Accessibility,
    int Min,
    int Max,
    int MinV3,
    int MaxV3);

internal sealed record EnumModel(
    string FullName,
    string Name,
    string UnderlyingType,
    bool IsFlags,
    EquatableArray<EnumMemberModel> Members,
    EquatableArray<string> ReservedValues);

/// <summary>A member of an enumeration; <see cref="Until"/> is the last version that has it, or 0 if it was never removed.</summary>
internal sealed record EnumMemberModel(string Name, string Value, int Since, int Until);

internal sealed record DiagnosticInfo(string Id, string Message, LocationInfo? Location)
{
    public Diagnostic ToDiagnostic()
    {
        var descriptor = new DiagnosticDescriptor(Id, "Invalid ISOXML model mapping", "{0}", "AgriSharp.IsoXml.Generators", DiagnosticSeverity.Error, isEnabledByDefault: true);
        return Diagnostic.Create(descriptor, Location?.ToLocation(), Message);
    }
}

internal sealed record LocationInfo(string FilePath, TextSpan Span, LinePositionSpan LineSpan)
{
    public static LocationInfo? From(Location? location)
    {
        return location?.SourceTree is null
            ? null
            : new LocationInfo(location.SourceTree.FilePath, location.SourceSpan, location.GetLineSpan().Span);
    }

    public Location ToLocation() => Location.Create(FilePath, Span, LineSpan);
}

/// <summary>An immutable array with value equality, for use in incremental generator models.</summary>
internal readonly struct EquatableArray<T> : IEquatable<EquatableArray<T>>, IEnumerable<T>
    where T : IEquatable<T>
{
    private readonly ImmutableArray<T> _items;

    public EquatableArray(IEnumerable<T> items)
    {
        _items = items.ToImmutableArray();
    }

    public int Count => _items.IsDefault ? 0 : _items.Length;

    public bool Equals(EquatableArray<T> other) => this.SequenceEqual(other);

    public override bool Equals(object? obj) => obj is EquatableArray<T> other && Equals(other);

    public override int GetHashCode()
    {
        var hash = 17;
        foreach (var item in this)
        {
            hash = (hash * 31) + item.GetHashCode();
        }

        return hash;
    }

    public IEnumerator<T> GetEnumerator() => (_items.IsDefault ? ImmutableArray<T>.Empty : _items).AsEnumerable().GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
