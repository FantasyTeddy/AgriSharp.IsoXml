using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace AgriSharp.IsoXml.Generators;

/// <summary>Turns a model class annotated with <c>[IsoElement]</c> into an <see cref="ElementModel"/>.</summary>
internal static class ModelParser
{
    public const string Namespace = "AgriSharp.IsoXml.Serialization";
    public const string ElementAttribute = Namespace + ".IsoElementAttribute";
    private const string AttrAttribute = Namespace + ".IsoAttrAttribute";
    private const string ChildAttribute = Namespace + ".IsoChildAttribute";
    private const string SinceAttribute = Namespace + ".IsoSinceAttribute";
    private const string UntilAttribute = Namespace + ".IsoUntilAttribute";
    private const string ReservedValuesAttribute = Namespace + ".IsoReservedValuesAttribute";
    private const string IsoIdType = "AgriSharp.IsoXml.Model.IsoId";
    private const string RefType = "AgriSharp.IsoXml.Model.Ref<T>";

    private const string IsoListType = "AgriSharp.IsoXml.Model.IsoList<T>";
    private const int DefaultSince = 3;

    // Value types of the model that the reader and writer handle like numbers: parsed, kept raw if written differently.
    private static readonly Dictionary<string, AttrKind> ValueTypes = new()
    {
        ["AgriSharp.IsoXml.Model.IsoDdi"] = AttrKind.Ddi,
        ["AgriSharp.IsoXml.Model.IsoName"] = AttrKind.Name,
        ["AgriSharp.IsoXml.Model.IsoStructureLabel"] = AttrKind.StructureLabel,
        ["AgriSharp.IsoXml.Model.IsoLocalizationLabel"] = AttrKind.LocalizationLabel,
        ["AgriSharp.IsoXml.Model.IsoDateTime"] = AttrKind.DateTime,
        ["System.TimeSpan"] = AttrKind.Duration,
        ["System.DateTime"] = AttrKind.GpsDate,
    };

    private static readonly SymbolDisplayFormat TypeFormat = SymbolDisplayFormat.FullyQualifiedFormat
        .AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    public static ElementModel Parse(GeneratorAttributeSyntaxContext context, CancellationToken cancellationToken)
    {
        var type = (INamedTypeSymbol)context.TargetSymbol;
        var diagnostics = new List<DiagnosticInfo>();
        var attribute = context.Attributes[0];
        var code = attribute.ConstructorArguments[0].Value as string ?? string.Empty;

        var isPartial = type.DeclaringSyntaxReferences
            .Select(r => r.GetSyntax(cancellationToken))
            .OfType<ClassDeclarationSyntax>()
            .Any(c => c.Modifiers.Any(SyntaxKind.PartialKeyword));
        if (!isPartial)
        {
            diagnostics.Add(Error("ISOXGEN001", $"Model class '{type.Name}' must be declared partial.", type));
        }

        var attributes = new List<AttrModel>();
        var nextBit = 0;
        var children = new List<ChildModel>();
        var enums = new List<EnumModel>();

        foreach (var property in type.GetMembers().OfType<IPropertySymbol>())
        {
            cancellationToken.ThrowIfCancellationRequested();
            var attrData = FindAttribute(property, AttrAttribute);
            var childData = FindAttribute(property, ChildAttribute);
            if (attrData is null && childData is null)
            {
                continue;
            }

            if (!property.IsPartialDefinition)
            {
                diagnostics.Add(Error("ISOXGEN002", $"Mapped property '{property.Name}' must be a partial property without an implementation.", property));
                continue;
            }

            if (attrData is not null)
            {
                var parsed = ParseAttribute(property, attrData, enums, diagnostics, ref nextBit);
                if (parsed is not null)
                {
                    attributes.Add(parsed);
                }
            }
            else
            {
                var parsed = ParseChild(property, diagnostics);
                if (parsed is not null)
                {
                    children.Add(parsed);
                }
            }
        }

        if (nextBit > 32)
        {
            diagnostics.Add(Error("ISOXGEN008", $"Model class '{type.Name}' has more than 32 required non-nullable attributes.", type));
        }

        return new ElementModel(
            type.ContainingNamespace.ToDisplayString(),
            type.Name,
            code,
            GetSince(attribute),
            new EquatableArray<AttrModel>(attributes),
            new EquatableArray<ChildModel>(children),
            new EquatableArray<EnumModel>(enums),
            new EquatableArray<DiagnosticInfo>(diagnostics));
    }

    private static AttrModel? ParseAttribute(IPropertySymbol property, AttributeData data, List<EnumModel> enums, List<DiagnosticInfo> diagnostics, ref int nextBit)
    {
        var xmlName = data.ConstructorArguments[0].Value as string ?? string.Empty;
        var required = data.NamedArguments.FirstOrDefault(a => a.Key == "Required").Value.Value is true;
        var propertyType = property.Type.ToDisplayString(TypeFormat);

        // Unwrap Nullable<T>; for reference types the nullable annotation decides.
        ITypeSymbol valueType = property.Type;
        bool nullable;
        if (property.Type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } wrapper)
        {
            valueType = wrapper.TypeArguments[0];
            nullable = true;
        }
        else
        {
            nullable = !property.Type.IsValueType && property.Type.NullableAnnotation == NullableAnnotation.Annotated;
        }

        AttrKind kind;
        string? targetType = null;
        string? converter = null;

        if (valueType.TypeKind == TypeKind.Enum && valueType is INamedTypeSymbol enumType)
        {
            kind = AttrKind.Enum;
            converter = Namespace + "." + enumType.Name + "Converter";
            if (ParseEnum(enumType, property, diagnostics) is not { } parsed)
            {
                return null;
            }

            enums.Add(parsed);
        }
        else if (valueType.ToDisplayString() == IsoIdType)
        {
            kind = AttrKind.Id;
        }
        else if (ValueTypes.TryGetValue(valueType.ToDisplayString(), out var valueKind))
        {
            kind = valueKind;
        }
        else if (valueType.SpecialType == SpecialType.System_String)
        {
            kind = AttrKind.String;
        }
        else if (valueType is INamedTypeSymbol { IsGenericType: true } named && named.OriginalDefinition.ToDisplayString() == RefType)
        {
            kind = AttrKind.Ref;
            targetType = named.TypeArguments[0].ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        }
        else
        {
            switch (valueType.SpecialType)
            {
                case SpecialType.System_Byte: kind = AttrKind.Byte; break;
                case SpecialType.System_UInt16: kind = AttrKind.UInt16; break;
                case SpecialType.System_Int32: kind = AttrKind.Int32; break;
                case SpecialType.System_UInt32: kind = AttrKind.UInt32; break;
                case SpecialType.System_Int64: kind = AttrKind.Int64; break;
                case SpecialType.System_UInt64: kind = AttrKind.UInt64; break;
                case SpecialType.System_Double: kind = AttrKind.Double; break;
                default:
                    diagnostics.Add(Error("ISOXGEN003", $"Property '{property.Name}' has unsupported type '{propertyType}'.", property));
                    return null;
            }
        }

        var emptySince = data.NamedArguments.FirstOrDefault(a => a.Key == "EmptySince").Value.Value is int empty ? empty : 0;
        if (emptySince != 0 && kind is AttrKind.String or AttrKind.Id or AttrKind.Ref)
        {
            diagnostics.Add(Error("ISOXGEN010", $"Property '{property.Name}': EmptySince applies only to values other than strings, IDs and references.", property));
            return null;
        }

        // Required value attributes are non-nullable, with presence tracked in a bit; optional attributes,
        // IDs (none until one is given), references (no "empty reference" exists) and attributes that may be empty are nullable.
        var mustBeNullable = !required || kind is AttrKind.Id or AttrKind.Ref || emptySince != 0;
        if (mustBeNullable && !nullable)
        {
            diagnostics.Add(Error("ISOXGEN004", $"Property '{property.Name}' must be nullable: it is optional, an ID, a reference or may be empty (EmptySince).", property));
            return null;
        }

        if (!mustBeNullable && nullable)
        {
            diagnostics.Add(Error("ISOXGEN007", $"Property '{property.Name}' must not be nullable: required attributes use their default value when missing.", property));
            return null;
        }

        var fractionDigits = data.NamedArguments.FirstOrDefault(a => a.Key == "FractionDigits").Value.Value is int digits ? digits : -1;
        if (fractionDigits != -1 && (kind != AttrKind.Double || fractionDigits < 0))
        {
            diagnostics.Add(Error("ISOXGEN009", $"Property '{property.Name}': FractionDigits applies only to a double, and must not be negative.", property));
            return null;
        }

        var timeUnit = data.NamedArguments.FirstOrDefault(a => a.Key == "TimeUnit").Value.Value is int unit ? unit : 0;
        var signed = data.NamedArguments.FirstOrDefault(a => a.Key == "Signed").Value.Value is true;
        // IsoTimeUnit: 1 Seconds, 2 Milliseconds (a TimeSpan); 3 DaysSince1980 (a DateTime, a GPS date).
        var unitFits = kind switch
        {
            AttrKind.Duration => timeUnit is 1 or 2,
            AttrKind.GpsDate => timeUnit == 3,
            _ => timeUnit == 0,
        };
        if (!unitFits || (signed && kind != AttrKind.Duration))
        {
            diagnostics.Add(Error("ISOXGEN011", $"Property '{property.Name}': a TimeSpan needs TimeUnit Seconds or Milliseconds, a DateTime TimeUnit DaysSince1980; other types take no TimeUnit, and Signed applies only to a TimeSpan.", property));
            return null;
        }

        var maxLength = data.NamedArguments.FirstOrDefault(a => a.Key == "MaxLength").Value.Value is int length ? length : 0;
        var min = data.NamedArguments.FirstOrDefault(a => a.Key == "Min").Value.Value is double low ? low : double.NaN;
        var max = data.NamedArguments.FirstOrDefault(a => a.Key == "Max").Value.Value is double high ? high : double.NaN;
        var pattern = data.NamedArguments.FirstOrDefault(a => a.Key == "Pattern").Value.Value as string;
        var collapse = data.NamedArguments.FirstOrDefault(a => a.Key == "CollapseWhiteSpace").Value.Value is true;
        var numeric = kind is AttrKind.Byte or AttrKind.UInt16 or AttrKind.Int32 or AttrKind.UInt32 or AttrKind.Int64 or AttrKind.UInt64
            or AttrKind.Double or AttrKind.Enum or AttrKind.Duration or AttrKind.GpsDate;
        if ((!double.IsNaN(min) || !double.IsNaN(max)) && !numeric)
        {
            diagnostics.Add(Error("ISOXGEN013", $"Property '{property.Name}': Min and Max apply only to numbers, enumerations, durations and GPS dates.", property));
            return null;
        }

        if ((maxLength != 0 || pattern is not null || collapse) && kind != AttrKind.String)
        {
            diagnostics.Add(Error("ISOXGEN014", $"Property '{property.Name}': MaxLength, Pattern and CollapseWhiteSpace apply only to strings.", property));
            return null;
        }

        var bit = nullable ? -1 : nextBit++;
        var setter = property.SetMethod;
        return new AttrModel(
            property.Name,
            FieldName(property.Name),
            xmlName,
            kind,
            propertyType,
            targetType,
            converter,
            required,
            GetSince(data),
            Keyword(property.DeclaredAccessibility),
            setter is not null && setter.DeclaredAccessibility != property.DeclaredAccessibility ? Keyword(setter.DeclaredAccessibility) : null,
            setter is not null,
            !nullable,
            bit,
            fractionDigits,
            emptySince,
            timeUnit,
            signed,
            maxLength,
            min,
            max,
            pattern,
            collapse);
    }

    private static ChildModel? ParseChild(IPropertySymbol property, List<DiagnosticInfo> diagnostics)
    {
        if (property.Type is not INamedTypeSymbol { IsGenericType: true } list
            || list.OriginalDefinition.ToDisplayString() != IsoListType)
        {
            diagnostics.Add(Error("ISOXGEN005", $"Child property '{property.Name}' must be of type IsoList<T>.", property));
            return null;
        }

        var elementType = list.TypeArguments[0];
        var elementAttribute = FindAttribute(elementType, ElementAttribute);
        if (elementAttribute?.ConstructorArguments[0].Value is not string code)
        {
            diagnostics.Add(Error("ISOXGEN006", $"The element type of '{property.Name}' has no [IsoElement] attribute.", property));
            return null;
        }

        var data = FindAttribute(property, ChildAttribute)!;
        int Named(string name, int fallback) => data.NamedArguments.FirstOrDefault(a => a.Key == name).Value.Value is int v ? v : fallback;
        return new ChildModel(
            property.Name,
            FieldName(property.Name),
            elementType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            code,
            Keyword(property.DeclaredAccessibility),
            Named("Min", 0),
            Named("Max", -1),
            Named("MinV3", -1),
            Named("MaxV3", -1));
    }

    private static EnumModel? ParseEnum(INamedTypeSymbol type, IPropertySymbol property, List<DiagnosticInfo> diagnostics)
    {
        var flags = type.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == "System.FlagsAttribute");
        var members = new List<EnumMemberModel>();
        foreach (var field in type.GetMembers().OfType<IFieldSymbol>())
        {
            if (!field.HasConstantValue)
            {
                continue;
            }

            var since = FindAttribute(field, SinceAttribute)?.ConstructorArguments[0].Value is int v ? v : DefaultSince;
            var until = FindAttribute(field, UntilAttribute)?.ConstructorArguments[0].Value is int u ? u : 0;
            if (flags && until != 0)
            {
                diagnostics.Add(Error("ISOXGEN012", $"Enum '{type.Name}': IsoUntil does not apply to a flags enum.", property));
                return null;
            }

            members.Add(new EnumMemberModel(field.Name, System.Convert.ToString(field.ConstantValue, CultureInfo.InvariantCulture) ?? "0", since, until));
        }

        var reservedNumbers = FindAttribute(type, ReservedValuesAttribute)?.ConstructorArguments[0].Values
            .Select(v => System.Convert.ToInt64(v.Value, CultureInfo.InvariantCulture)).ToList() ?? [];
        var (min, max) = type.EnumUnderlyingType?.SpecialType switch
        {
            SpecialType.System_Byte => (byte.MinValue, byte.MaxValue),
            SpecialType.System_SByte => (sbyte.MinValue, sbyte.MaxValue),
            SpecialType.System_Int16 => (short.MinValue, short.MaxValue),
            SpecialType.System_UInt16 => (ushort.MinValue, ushort.MaxValue),
            SpecialType.System_UInt32 => (uint.MinValue, uint.MaxValue),
            _ => ((long)int.MinValue, (long)int.MaxValue),
        };
        var memberValues = new HashSet<string>(members.Select(m => m.Value));
        if (reservedNumbers.Count > 0
            && (flags
                || reservedNumbers.Distinct().Count() != reservedNumbers.Count
                || reservedNumbers.Any(v => v < min || v > max || memberValues.Contains(v.ToString(CultureInfo.InvariantCulture)))))
        {
            diagnostics.Add(Error("ISOXGEN012", $"Enum '{type.Name}': IsoReservedValues applies only to an enum that is not a flags enum, and lists distinct values without a member that the underlying type holds.", property));
            return null;
        }

        var reserved = reservedNumbers.Select(v => v.ToString(CultureInfo.InvariantCulture));

        return new EnumModel(
            type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            type.Name,
            type.EnumUnderlyingType?.ToDisplayString() ?? "int",
            flags,
            new EquatableArray<EnumMemberModel>(members),
            new EquatableArray<string>(reserved));
    }

    private static AttributeData? FindAttribute(ISymbol symbol, string fullName)
    {
        return symbol.GetAttributes().FirstOrDefault(a => a.AttributeClass?.ToDisplayString() == fullName);
    }

    private static int GetSince(AttributeData data)
    {
        return data.NamedArguments.FirstOrDefault(a => a.Key == "Since").Value.Value is int since ? since : DefaultSince;
    }

    private static string FieldName(string propertyName) => "_" + char.ToLowerInvariant(propertyName[0]) + propertyName.Substring(1);

    private static string Keyword(Accessibility accessibility) => accessibility switch
    {
        Accessibility.Public => "public",
        Accessibility.Internal => "internal",
        Accessibility.Protected => "protected",
        Accessibility.ProtectedOrInternal => "protected internal",
        Accessibility.ProtectedAndInternal => "private protected",
        _ => "private",
    };

    private static DiagnosticInfo Error(string id, string message, ISymbol symbol)
    {
        return new DiagnosticInfo(id, message, LocationInfo.From(symbol.Locations.FirstOrDefault()));
    }
}
