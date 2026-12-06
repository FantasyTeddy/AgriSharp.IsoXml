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
            enums.Add(ParseEnum(enumType));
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
        // IDs (assigned on save), references (no "empty reference" exists) and attributes that may be empty are nullable.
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
            emptySince);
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

        return new ChildModel(
            property.Name,
            FieldName(property.Name),
            elementType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            code,
            Keyword(property.DeclaredAccessibility));
    }

    private static EnumModel ParseEnum(INamedTypeSymbol type)
    {
        var members = new List<EnumMemberModel>();
        foreach (var field in type.GetMembers().OfType<IFieldSymbol>())
        {
            if (!field.HasConstantValue)
            {
                continue;
            }

            var since = FindAttribute(field, SinceAttribute)?.ConstructorArguments[0].Value is int v ? v : DefaultSince;
            members.Add(new EnumMemberModel(field.Name, System.Convert.ToString(field.ConstantValue, CultureInfo.InvariantCulture) ?? "0", since));
        }

        return new EnumModel(
            type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            type.Name,
            type.EnumUnderlyingType?.ToDisplayString() ?? "int",
            type.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == "System.FlagsAttribute"),
            new EquatableArray<EnumMemberModel>(members));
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
