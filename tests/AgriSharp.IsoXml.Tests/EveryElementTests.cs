using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Serialization;
using AgriSharp.IsoXml.Storage;

namespace AgriSharp.IsoXml.Tests;

/// <summary>
/// Every element type in every place the model allows it, the link list's included, with every attribute set: the
/// generated members must save and load, clone and convert each of them, whatever kind of value it holds.
/// </summary>
public sealed class EveryElementTests
{
    // Set by the set itself: the version and origin of the file.
    private static readonly string[] Fixed = ["VersionMajor", "VersionMinor", "DataTransferOrigin"];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Every_attribute_of_every_element_is_saved_and_loaded()
    {
        var set = Filled();

        var store = new MemoryTaskDataStore();
        await set.SaveAsync(store, cancellationToken: Ct);
        var loaded = (await TaskDataSet.LoadAsync(store, cancellationToken: Ct)).TaskDataSet;

        AssertSameValues(set.TaskData, loaded.TaskData);
        AssertSameValues(set.LinkList!, loaded.LinkList!);
    }

    [Fact]
    public void Every_attribute_of_every_element_is_cloned()
    {
        var set = Filled();

        AssertSameValues(set.TaskData, set.TaskData.DeepClone());
        AssertSameValues(set.LinkList!, set.LinkList!.DeepClone());
    }

    [Fact]
    public async Task Converting_every_element_to_version_3_removes_what_it_does_not_define_and_keeps_the_rest()
    {
        var set = Filled(forVersion3: true);
        var before = WithDescendants(set.TaskData).ToDictionary(e => e, e => Version3Values(e).ToList());

        var conversion = await set.ConvertAsync(IsoVersion.V3, cancellationToken: Ct);
        var save = await set.SaveAsync(new MemoryTaskDataStore(), cancellationToken: Ct);

        var errors = conversion.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString()).ToList();
        Assert.True(errors.Count == 0, string.Join("\n", errors));
        DiagnosticDescriptor[] version = [IsoXmlDiagnostics.NotDefinedInVersion, IsoXmlDiagnostics.RemovedInVersion];
        Assert.Empty(save.Diagnostics.Where(d => version.Contains(d.Descriptor)).Select(d => d.Message));
        Assert.Null(set.LinkList);

        // What version 3 defines stays: every element whose ancestors it all defines, with every value it defines.
        var after = WithDescendants(set.TaskData).ToList();
        Assert.Equal(before.Keys.Where(e => Ancestry(e).All(a => SinceOf(a) <= IsoVersion.V3)).Select(Path), after.Select(Path));
        foreach (var element in after)
        {
            Assert.Equal(before[element], Version3Values(element));
        }
    }

    /// <summary>
    /// A set with every element type in every place, a link list, every attribute set, and every reference resolved.
    /// For version 3, values it defines, no point files (whose points conversion would need to read), and line strings
    /// of two points.
    /// </summary>
    private static TaskDataSet Filled(bool forVersion3 = false)
    {
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis)
        {
            LinkList = new IsoLinkList { VersionMajor = IsoVersion.V4, VersionMinor = 3 },
        };
        TestModels.FillEveryChild(set.TaskData);
        TestModels.FillEveryChild(set.LinkList);
        if (forVersion3)
        {
            foreach (var lineString in set.TaskData.GetDescendantElements().OfType<IsoLineString>().ToList())
            {
                lineString.Points.Add(new IsoPoint());
            }
        }

        List<IsoElement> elements = [.. WithDescendants(set.TaskData), .. WithDescendants(set.LinkList)];
        var number = 0;
        foreach (var element in elements)
        {
            foreach (var (property, attribute) in AttributesOf(element).Where(a => !IsReference(a.Property) && !Fixed.Contains(a.Attribute.Name)))
            {
                property.SetValue(element, Sample(element, property, attribute, ++number, forVersion3));
            }
        }

        foreach (var element in elements)
        {
            foreach (var (property, _) in AttributesOf(element).Where(a => IsReference(a.Property)))
            {
                var targetType = property.PropertyType.GetGenericArguments()[0];
                var target = elements.First(e => targetType.IsInstanceOfType(e) && e is IIsoIdentifiable { Id: not null });
                var to = typeof(Ref).GetMethod(nameof(Ref.To))!.MakeGenericMethod(targetType);
                property.SetValue(element, to.Invoke(null, [target]));
            }
        }

        return set;
    }

    private static object? Sample(IsoElement element, PropertyInfo property, IsoAttrAttribute attribute, int number, bool forVersion3)
    {
        var type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
        if (type == typeof(string))
        {
            return attribute.Pattern switch
            {
                null => "S",
                "GRD[0-9][0-9][0-9][0-9][0-9]" => $"GRD{number:D5}",
                "PNT([0-9]){5}" => forVersion3 ? null : $"PNT{number:D5}",
                "TLG[0-9][0-9][0-9][0-9][0-9]" => $"TLG{number:D5}",
                "([0-9]|[A-Z]){8}.([0-9]|[A-Z]){3}" => $"FILE{number:D4}.PDF",
                var pattern => throw new InvalidOperationException($"Add a sample for the pattern {pattern}."),
            };
        }

        if (type.IsEnum)
        {
            // The last value defined (for version 3, that it defines), not the default; for flags, all of them.
            var since = Type.GetType($"AgriSharp.IsoXml.Serialization.{type.Name}Converter, AgriSharp.IsoXml")?.GetMethod("GetSince");
            var values = type.GetFields(BindingFlags.Public | BindingFlags.Static).Select(f => f.GetValue(null)!)
                .Where(v => !forVersion3 || since is null || (IsoVersion)since.Invoke(null, [v])! <= IsoVersion.V3).ToList();
            return type.IsDefined(typeof(FlagsAttribute))
                ? Enum.ToObject(type, values.Aggregate(0L, (all, v) => all | Convert.ToInt64(v, CultureInfo.InvariantCulture)))
                : values[^1];
        }

        var minimum = double.IsNaN(attribute.Min) ? 0 : attribute.Min;
        var maximum = double.IsNaN(attribute.Max) ? double.MaxValue : attribute.Max;
        var whole = Math.Min(minimum + 1, maximum);

        // A fraction with as many digits as the value may have, up to 9, so that a writer dropping digits is noticed.
        var fraction = attribute.FractionDigits == 0 ? 0 : Math.Round(0.123456789, attribute.FractionDigits is > 0 and < 9 ? attribute.FractionDigits : 9);
        var fractional = minimum + 1 + fraction <= maximum ? minimum + 1 + fraction : minimum + fraction <= maximum ? minimum + fraction : maximum;

        return type switch
        {
            _ when type == typeof(IsoId) => new IsoId(element.ElementCode, number),
            _ when type == typeof(byte) => (byte)whole,
            _ when type == typeof(ushort) => (ushort)whole,
            _ when type == typeof(int) => (int)whole,
            _ when type == typeof(uint) => (uint)whole,
            _ when type == typeof(long) => (long)whole,
            _ when type == typeof(double) => fractional,
            _ when type == typeof(IsoDdi) => new IsoDdi(0x0001),
            _ when type == typeof(IsoName) => new IsoName(0xA00084000DE0F5D4),
            _ when type == typeof(IsoStructureLabel) => new IsoStructureLabel([1, 2, 3, 4, 5, 6, 7]),
            _ when type == typeof(IsoLocalizationLabel) => new IsoLocalizationLabel([0xFF, 0x6A, 0x6A, 0x40, 0x00, 0x00, 0x01]),
            _ when type == typeof(IsoDateTime) => new IsoDateTime(new DateTime(2024, 5, 6, 7, 8, 9), TimeSpan.FromHours(2)),
            _ when type == typeof(DateTime) => new DateTime(2024, 5, 6, 0, 0, 0, DateTimeKind.Utc),
            _ when type == typeof(TimeSpan) => attribute.TimeUnit == IsoTimeUnit.Milliseconds
                ? TimeSpan.FromMilliseconds(1234)
                : TimeSpan.FromSeconds(whole),
            _ => throw new InvalidOperationException($"Add a sample for {type.Name} ({element.ElementCode}.{attribute.Name})."),
        };
    }

    private static void AssertSameValues(IsoElement expected, IsoElement actual)
    {
        var before = WithDescendants(expected).ToList();
        var after = WithDescendants(actual).ToList();
        Assert.Equal(before.Select(Path), after.Select(Path));
        for (var i = 0; i < before.Count; i++)
        {
            foreach (var (property, attribute) in AttributesOf(before[i]))
            {
                var name = $"{Path(before[i])}.{attribute.Name} ({property.Name})";
                var was = Text(property.GetValue(before[i]));
                Assert.True(was != "(null)", name + " was not set");
                Assert.True(was == Text(property.GetValue(after[i])), $"{name}: {was} became {Text(property.GetValue(after[i]))}");
            }
        }
    }

    /// <summary>The values of the attributes version 3 defines, as text, except the version itself.</summary>
    private static IEnumerable<string> Version3Values(IsoElement element) =>
        AttributesOf(element).Where(a => a.Attribute.Since <= IsoVersion.V3 && !Fixed.Contains(a.Attribute.Name)).Select(a => a.Attribute.Name + "=" + Text(a.Property.GetValue(element)));

    private static IEnumerable<IsoElement> WithDescendants(IsoElement element) => [element, .. element.GetDescendantElements()];

    private static IEnumerable<IsoElement> Ancestry(IsoElement element)
    {
        for (var e = element; e is not null; e = e.Parent)
        {
            yield return e;
        }
    }

    private static IsoVersion SinceOf(IsoElement element) => element.GetType().GetCustomAttribute<IsoElementAttribute>()!.Since;

    /// <summary>The element's path of codes, e.g. <c>PFD/GGP/GPN/PLN/LSG/PNT</c>.</summary>
    private static string Path(IsoElement element) => string.Join("/", Ancestry(element).Reverse().Select(e => e.ElementCode));

    private static string Text(object? value) => value switch
    {
        null => "(null)",
        DateTime time => time.ToString("o", CultureInfo.InvariantCulture),
        double number => number.ToString("R", CultureInfo.InvariantCulture),
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ when value.GetType() is { IsGenericType: true } type && type.GetGenericTypeDefinition() == typeof(Ref<>) =>
            "Ref " + type.GetProperty(nameof(Ref<IsoTask>.Id))!.GetValue(value),
        _ => value.ToString() ?? "(null)",
    };

    private static bool IsReference(PropertyInfo property) =>
        property.PropertyType is { IsGenericType: true } type && type.GetGenericTypeDefinition() == typeof(Ref<>);

    private static IEnumerable<(PropertyInfo Property, IsoAttrAttribute Attribute)> AttributesOf(IsoElement element) =>
        element.GetType().GetProperties()
            .Select(p => (Property: p, Attribute: p.GetCustomAttribute<IsoAttrAttribute>()))
            .Where(a => a.Attribute is not null)
            .OrderBy(a => a.Attribute!.Name, StringComparer.Ordinal) // .NET Framework may change the order between calls
            .Select(a => (a.Property, a.Attribute!));
}
