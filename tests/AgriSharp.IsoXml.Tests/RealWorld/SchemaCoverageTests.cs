using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Xml.Linq;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Serialization;

namespace AgriSharp.IsoXml.Tests.RealWorld;

/// <summary>
/// The model against the ISO 11783-10 schemas (TaskFile V3-3, TaskFile V4-3 with Common V4-3, LinkListFile V4-3), in the copy isoxml-js
/// keeps, downloaded like the other test files. Every typed element exists there since the typed version; every typed
/// attribute exists there with the same required status per version and since the typed version; every value of a typed
/// integer enumeration is a value of each version that defines values, since the typed version and, for a value
/// typed as removed, only up to its last version (values listed as reserved count as typed); every range, string
/// length and pattern the schemas give is typed for the structural checks, and so are every decimal's fraction digits,
/// the version since which an attribute may be empty, the child kinds each content model lists (both ways) and every
/// child count it enforces; and every element and attribute the schemas define is typed or listed in
/// <c>schema-not-typed.txt</c>.
/// Not compared: attribute types (except whether a duration is signed), and the hexadecimal and ID patterns, which their
/// types check.
/// </summary>
public sealed class SchemaCoverageTests
{
    private static readonly XNamespace Xs = "http://www.w3.org/2001/XMLSchema";

    [Fact]
    public async Task The_model_matches_the_schemas_and_covers_them_or_lists_what_is_not_typed()
    {
        await TestFiles.RequireAsync();
        var v3 = ReadSchema("ISO11783_TaskFile_V3-3.xsd");
        var v4 = ReadSchema("ISO11783_TaskFile_V4-3.xsd", "ISO11783_Common_V4-3.xsd", "ISO11783_LinkListFile_V4-3.xsd");
        var notTyped = ReadNotTyped();
        var contentV3 = ReadContent("ISO11783_TaskFile_V3-3.xsd");
        var contentV4 = ReadContent("ISO11783_TaskFile_V4-3.xsd", "ISO11783_Common_V4-3.xsd", "ISO11783_LinkListFile_V4-3.xsd");
        var problems = new List<string>();

        var model = typeof(IsoElement).Assembly.GetTypes()
            .Select(t => (Type: t, Element: t.GetCustomAttribute<IsoElementAttribute>()))
            .Where(x => x.Element is not null && x.Element.Code != "XFC") // the external file root has a schema of its own
            .ToDictionary(x => x.Element!.Code, x => (x.Type, x.Element!));

        foreach (var entry in model.OrderBy(m => m.Key, StringComparer.Ordinal))
        {
            var code = entry.Key;
            var (type, element) = entry.Value;
            v3.TryGetValue(code, out var inV3);
            v4.TryGetValue(code, out var inV4);
            if (inV3 is null && inV4 is null)
            {
                problems.Add($"{code}: typed, but no schema defines it");
                continue;
            }

            var since = inV3 is not null ? IsoVersion.V3 : IsoVersion.V4;
            if (element.Since != since)
            {
                problems.Add($"{code}: typed since {element.Since}, the schemas define it since {since}");
            }

            CheckChildren(code, type, since, contentV3.TryGetValue(code, out var childrenV3) ? childrenV3 : null, contentV4.TryGetValue(code, out var childrenV4) ? childrenV4 : null, problems);

            var attributes = type.GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                .Select(p => (Property: p, Attr: p.GetCustomAttribute<IsoAttrAttribute>()))
                .Where(x => x.Attr is not null)
                .ToList();
            foreach (var (property, attr) in attributes)
            {
                CheckAttribute(code, property, attr!, Find(inV3, attr!.Name), Find(inV4, attr.Name), since, problems);
                CheckRestrictions(code, property, attr!, Find(inV3, attr.Name), Find(inV4, attr.Name), problems);
            }

            var typedNames = new HashSet<string>(attributes.Select(a => a.Attr!.Name), StringComparer.Ordinal);
            foreach (var name in (inV3?.Keys ?? Enumerable.Empty<string>()).Union(inV4?.Keys ?? Enumerable.Empty<string>()).Where(n => !typedNames.Contains(n)))
            {
                if (!notTyped.Remove($"{code}.{name}"))
                {
                    problems.Add($"{code}.{name}: defined by the schemas, neither typed nor listed as not typed");
                }
            }
        }

        foreach (var code in v3.Keys.Union(v4.Keys).Where(c => !model.ContainsKey(c)))
        {
            if (!notTyped.Remove(code))
            {
                problems.Add($"{code}: defined by the schemas, neither typed nor listed as not typed");
            }
        }

        problems.AddRange(notTyped.Select(n => $"{n}: listed as not typed, but it is typed or the schemas do not define it"));
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems.OrderBy(p => p, StringComparer.Ordinal)));
    }

    private static SchemaAttribute? Find(Dictionary<string, SchemaAttribute>? attributes, string name) =>
        attributes is not null && attributes.TryGetValue(name, out var attribute) ? attribute : null;

    private static void CheckAttribute(
        string code, PropertyInfo property, IsoAttrAttribute attr, SchemaAttribute? inV3, SchemaAttribute? inV4, IsoVersion elementSince, List<string> problems)
    {
        var name = $"{code}.{attr.Name}";
        if (inV3 is null && inV4 is null)
        {
            problems.Add($"{name}: typed, but no schema defines it");
            return;
        }

        foreach (var (version, schema) in new[] { ("V3", inV3), ("V4", inV4) })
        {
            if (schema is not null && schema.Required != attr.Required)
            {
                problems.Add($"{name}: typed as {(attr.Required ? "required" : "optional")}, {version} defines it as {(schema.Required ? "required" : "optional")}");
            }
        }

        // An attribute of an element added in V4 may be typed since V3, the default: it cannot occur earlier anyway.
        var since = inV3 is not null ? IsoVersion.V3 : IsoVersion.V4;
        if (attr.Since != since && !(elementSince == IsoVersion.V4 && attr.Since == IsoVersion.V3))
        {
            problems.Add($"{name}: typed since {attr.Since}, the schemas define it since {since}");
        }

        // A duration's sign follows the XSD type: xs:long may be negative, xs:unsignedLong may not.
        if (property.PropertyType == typeof(TimeSpan) || property.PropertyType == typeof(TimeSpan?))
        {
            foreach (var schema in new[] { inV3, inV4 }.Where(s => s is not null))
            {
                if (schema!.BaseType != (attr.Signed ? "xs:long" : "xs:unsignedLong"))
                {
                    problems.Add($"{name}: typed as {(attr.Signed ? "signed" : "unsigned")}, the schemas define {schema.BaseType}");
                }
            }
        }

        // The version number's values are the versions themselves, not values added in a version.
        var enumType = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
        if (!enumType.IsEnum || enumType.GetCustomAttribute<FlagsAttribute>() is not null || enumType == typeof(IsoVersion))
        {
            return;
        }

        var values = (inV3?.Values ?? []).Union(inV4?.Values ?? []).ToList();
        if (values.Count == 0)
        {
            return;
        }

        foreach (var field in enumType.GetFields(BindingFlags.Public | BindingFlags.Static))
        {
            var value = Convert.ToInt64(field.GetValue(null), CultureInfo.InvariantCulture);
            var fieldSince = field.GetCustomAttribute<IsoSinceAttribute>()?.Version ?? IsoVersion.V3;
            var fieldUntil = field.GetCustomAttribute<IsoUntilAttribute>()?.Version;
            if (!values.Contains(value))
            {
                problems.Add($"{name}: {enumType.Name}.{field.Name} ({value}) is not a value the schemas define");
            }
            else if (inV3 is not null && fieldSince != (inV3.Values.Contains(value) ? IsoVersion.V3 : IsoVersion.V4))
            {
                problems.Add($"{name}: {enumType.Name}.{field.Name} ({value}) is typed since {fieldSince}, the schemas differ");
            }
            else if (inV4 is { Values.Count: > 0 } && inV4.Values.Contains(value) == (fieldUntil == IsoVersion.V3))
            {
                problems.Add(fieldUntil == IsoVersion.V3
                    ? $"{name}: {enumType.Name}.{field.Name} ({value}) is typed until V3, but V4 defines it"
                    : $"{name}: {enumType.Name}.{field.Name} ({value}) is not a value V4 defines");
            }
        }

        var reserved = enumType.GetCustomAttribute<IsoReservedValuesAttribute>()?.Values.Select(v => (long)v) ?? [];
        var defined = enumType.GetFields(BindingFlags.Public | BindingFlags.Static).Select(f => Convert.ToInt64(f.GetValue(null), CultureInfo.InvariantCulture)).Concat(reserved).ToList();
        problems.AddRange(reserved.Except(values).Select(v => $"{name}: {enumType.Name} lists {v} as reserved, which is not a value the schemas define"));
        problems.AddRange(values.Except(defined).Select(v => $"{name}: the schemas define the value {v}, which {enumType.Name} lacks"));
    }

    /// <summary>The elements of schema files: code → attribute name → required status and integer enumeration values.</summary>
    private static Dictionary<string, Dictionary<string, SchemaAttribute>> ReadSchema(params string[] files)
    {
        var result = new Dictionary<string, Dictionary<string, SchemaAttribute>>(StringComparer.Ordinal);
        foreach (var file in files)
        {
            var entry = TestFiles.Files.Single(f => f.Source.Name == "isoxml-js" && f.Path == file);
            var root = XDocument.Load(TestFiles.LocalPath(entry)).Root!;
            foreach (var element in root.Elements(Xs + "element"))
            {
                var attributes = element.Descendants(Xs + "attribute").ToDictionary(
                    a => (string)a.Attribute("name")!,
                    a => new SchemaAttribute(
                        (string?)a.Attribute("use") == "required",
                        (string?)a.Descendants(Xs + "restriction").FirstOrDefault()?.Attribute("base") ?? (string?)a.Attribute("type"),
                        a.Descendants(Xs + "enumeration")
                            .Select(e => long.TryParse((string)e.Attribute("value")!, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : (long?)null)
                            .Where(v => v is not null).Select(v => v!.Value).ToList(),
                        Facet(a, "minInclusive"),
                        Facet(a, "maxInclusive"),
                        int.Parse(Facet(a, "maxLength") ?? Facet(a, "length") ?? "0", CultureInfo.InvariantCulture),
                        Facet(a, "pattern"),
                        Facet(a, "fractionDigits") is { } digits ? int.Parse(digits, CultureInfo.InvariantCulture) : null,
                        a.Descendants(Xs + "union").Any(u => ((string?)u.Attribute("memberTypes") ?? string.Empty).Split(' ').Contains("emptyString"))),
                    StringComparer.Ordinal);
                var code = (string)element.Attribute("name")!;
                if (result.ContainsKey(code))
                {
                    throw new InvalidDataException($"{file} defines {code} again.");
                }

                result.Add(code, attributes);
            }
        }

        return result;
    }

    private static string? Facet(XElement attribute, string name) =>
        (string?)attribute.Descendants(Xs + name).FirstOrDefault()?.Attribute("value");

    /// <summary>The content models of schema files: code → its choice.</summary>
    private static Dictionary<string, SchemaContent> ReadContent(params string[] files)
    {
        var result = new Dictionary<string, SchemaContent>(StringComparer.Ordinal);
        foreach (var file in files)
        {
            var entry = TestFiles.Files.Single(f => f.Source.Name == "isoxml-js" && f.Path == file);
            foreach (var element in XDocument.Load(TestFiles.LocalPath(entry)).Root!.Elements(Xs + "element"))
            {
                var choice = element.Element(Xs + "complexType")?.Element(Xs + "choice");
                if (choice is null)
                {
                    continue;
                }

                static int Occurs(XElement e, string name) =>
                    (string?)e.Attribute(name) is { } v ? (v == "unbounded" ? -1 : int.Parse(v, CultureInfo.InvariantCulture)) : 1;
                result.Add(
                    (string)element.Attribute("name")!,
                    new SchemaContent(
                        Occurs(choice, "minOccurs"),
                        Occurs(choice, "maxOccurs") != 1,
                        choice.Elements(Xs + "element").Select(c => ((string)c.Attribute("ref")!, Occurs(c, "minOccurs"), Occurs(c, "maxOccurs"))).ToList()));
            }
        }

        return result;
    }

    /// <summary>
    /// The counts of one child kind that a content model enforces. A choice that may be empty (it may occur zero times,
    /// or has a branch that may) sets no minimum; a choice that repeats lets no branch cap its kind.
    /// </summary>
    private static (int Min, int Max) Enforced(SchemaContent content, string code)
    {
        var child = content.Children.Single(c => c.Code == code);
        var emptiable = content.ChoiceMin == 0 || content.Children.Any(c => c.Min == 0);
        if (!emptiable && content.Children.Count > 1)
        {
            throw new InvalidDataException($"A choice that requires one of several kinds cannot be expressed per kind ({code}).");
        }

        return (emptiable ? 0 : content.ChoiceMin * child.Min, content.ChoiceRepeats ? -1 : child.Max);
    }

    /// <summary>
    /// The child kinds the model types for an element against those each version's content model lists, both ways: a
    /// kind is typed exactly when a version lists it, except that a kind whose element version 3 lacks may be typed for
    /// a version 3 parent (writing and conversion leave it out by its element's version), and their counts.
    /// </summary>
    private static void CheckChildren(
        string code, Type type, IsoVersion elementSince, SchemaContent? inV3, SchemaContent? inV4, List<string> problems)
    {
        var typed = type.GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Where(p => p.GetCustomAttribute<IsoChildAttribute>() is not null)
            .Select(p => p.PropertyType.GetGenericArguments()[0].GetCustomAttribute<IsoElementAttribute>()!)
            .ToList();
        foreach (var (version, content) in new[] { (IsoVersion.V3, inV3), (IsoVersion.V4, inV4) })
        {
            if (version < elementSince)
            {
                continue;
            }

            var listed = content?.Children.Select(c => c.Code).ToHashSet(StringComparer.Ordinal) ?? [];
            problems.AddRange(listed.Where(c => typed.All(t => t.Code != c)).Select(c => $"{code}/{c}: {version} lists it as a child, the model does not type it"));
            problems.AddRange(typed
                .Where(t => !listed.Contains(t.Code) && !(version == IsoVersion.V3 && t.Since == IsoVersion.V4))
                .Select(t => $"{code}/{t.Code}: typed as a child, {version} does not list it"));
        }

        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
        {
            if (property.GetCustomAttribute<IsoChildAttribute>() is not { } child)
            {
                continue;
            }

            var childCode = property.PropertyType.GetGenericArguments()[0].GetCustomAttribute<IsoElementAttribute>()!.Code;
            foreach (var (version, content) in new[] { (IsoVersion.V3, inV3), (IsoVersion.V4, inV4) })
            {
                if (content is null || content.Children.All(c => c.Code != childCode))
                {
                    continue;
                }

                var (min, max) = Enforced(content, childCode);
                var typedMin = version == IsoVersion.V3 && child.MinV3 >= 0 ? child.MinV3 : child.Min;
                var typedMax = version == IsoVersion.V3 && child.MaxV3 >= 0 ? child.MaxV3 : child.Max;
                if ((typedMin, typedMax) != (min, max))
                {
                    problems.Add($"{code}/{childCode}: typed as {typedMin} to {typedMax} in {version}, the schema enforces {min} to {max} (-1: any)");
                }
            }
        }
    }

    /// <summary>
    /// The schema's restrictions that the structural checks apply: ranges (in the unit of the file), string lengths and
    /// patterns. The version 4 facets apply where version 4 defines the attribute; version 3 must agree, except where
    /// the type checks the difference otherwise.
    /// </summary>
    private static void CheckRestrictions(string code, PropertyInfo property, IsoAttrAttribute attr, SchemaAttribute? inV3, SchemaAttribute? inV4, List<string> problems)
    {
        var name = $"{code}.{attr.Name}";
        var schema = inV4 ?? inV3;
        var type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
        if (schema is null)
        {
            return;
        }

        // The empty string: allowed since the first version whose type is a union with it.
        var emptySince = inV3 is { AllowsEmpty: true } ? IsoVersion.V3 : inV4 is { AllowsEmpty: true } ? IsoVersion.V4 : default;
        if (attr.EmptySince != emptySince)
        {
            problems.Add($"{name}: typed as empty since {attr.EmptySince}, the schemas allow the empty string since {emptySince} (0: never)");
        }

        // A decimal's fraction digits are version 4's, or any where it gives none; a double has none.
        if (type == typeof(double))
        {
            var digits = schema.BaseType == "xs:decimal" ? schema.FractionDigits ?? IsoAttrAttribute.AnyFractionDigits : -1;
            if (attr.FractionDigits != digits)
            {
                problems.Add($"{name}: typed with FractionDigits {attr.FractionDigits}, the schema's {schema.BaseType} gives {digits} (-1: a double)");
            }
        }

        if (type == typeof(IsoId) || type.IsGenericType)
        {
            return;
        }

        if (type == typeof(string))
        {
            // The external file name is checked by the set, which reports it as an invalid external file name.
            var pattern = name == "XFR.A" ? null : schema.Pattern;
            if (attr.Pattern != pattern)
            {
                problems.Add($"{name}: typed with pattern {attr.Pattern ?? "(none)"}, the schema has {pattern ?? "(none)"}");
            }

            var collapse = pattern is not null && schema.BaseType == "xs:ID";
            if (attr.CollapseWhiteSpace != collapse)
            {
                problems.Add($"{name}: typed with CollapseWhiteSpace {attr.CollapseWhiteSpace}, the schema's type is {schema.BaseType}");
            }

            if (attr.MaxLength != schema.MaxLength)
            {
                problems.Add($"{name}: typed with MaxLength {attr.MaxLength}, the schema allows {schema.MaxLength} (0: no limit)");
            }

            if (inV3 is not null && inV4 is not null && name != "XFR.A"
                && (inV3.Pattern, inV3.MaxLength, inV3.BaseType) != (inV4.Pattern, inV4.MaxLength, inV4.BaseType))
            {
                problems.Add($"{name}: the schemas' string restrictions differ between versions");
            }

            return;
        }

        static double Value(string? text) => text is null ? double.NaN : double.Parse(text, CultureInfo.InvariantCulture);
        if (!Value(schema.Min).Equals(attr.Min) || !Value(schema.Max).Equals(attr.Max))
        {
            problems.Add($"{name}: typed with range {attr.Min} to {attr.Max}, the schema has {schema.Min ?? "(none)"} to {schema.Max ?? "(none)"}");
        }

        // DPD.C: version 3 allows 0 to 3; the bit 4 is typed as a value of version 4.
        if (inV3 is not null && inV4 is not null && (inV3.Min, inV3.Max) != (inV4.Min, inV4.Max) && name != "DPD.C")
        {
            problems.Add($"{name}: the schemas' ranges differ between versions ({inV3.Min} to {inV3.Max}, {inV4.Min} to {inV4.Max})");
        }
    }

    private static HashSet<string> ReadNotTyped() => new(
        File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "RealWorld", "schema-not-typed.txt"))
            .Select(l => l.Split('#')[0].Trim())
            .Where(l => l.Length > 0),
        StringComparer.Ordinal);

    private sealed record SchemaAttribute(
        bool Required, string? BaseType, List<long> Values, string? Min, string? Max, int MaxLength, string? Pattern, int? FractionDigits, bool AllowsEmpty);

    /// <summary>An element's content model: whether the choice repeats, its minimum, and each child's occurrences.</summary>
    private sealed record SchemaContent(int ChoiceMin, bool ChoiceRepeats, List<(string Code, int Min, int Max)> Children);
}
