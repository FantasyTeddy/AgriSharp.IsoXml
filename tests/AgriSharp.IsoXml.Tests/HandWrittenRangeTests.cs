using System;
using System.Linq;
using System.Reflection;
using AgriSharp.IsoXml.Geometry;
using AgriSharp.IsoXml.Model;
using AgriSharp.IsoXml.Serialization;
using AgriSharp.IsoXml.TimeLogs;

namespace AgriSharp.IsoXml.Tests;

/// <summary>
/// Binary point files and TimeLogs check their values against ranges written out by hand, outside the attributes of
/// the model that the schema coverage test compares with the schema. These tests tie the two together.
/// </summary>
public sealed class HandWrittenRangeTests
{
    [Fact]
    public void A_point_file_holds_exactly_the_attributes_a_point_may_write_empty()
    {
        var empty = AttributesOf<IsoPoint>().Where(a => a.EmptySince != 0).Select(a => a.Name).OrderBy(n => n, StringComparer.Ordinal);

        Assert.Equal(empty, PointFileFormat.Layout.Select(f => f.Attribute).OrderBy(n => n, StringComparer.Ordinal));
    }

    [Fact]
    public void The_ranges_of_point_file_values_are_those_of_the_point_attributes()
    {
        foreach (var (field, attribute, _) in PointFileFormat.Layout.Where(f => f.Field != PointFileFields.Type))
        {
            var mapped = Attribute<IsoPoint>(attribute);
            AssertWhole(mapped);
            Assert.Equal(((long)mapped.Min, (long)mapped.Max), TaskDataSet.RangeOf(field));
        }

        var types = typeof(IsoPointType).GetFields(BindingFlags.Public | BindingFlags.Static).Select(f => (long)(IsoPointType)f.GetValue(null)!).OrderBy(t => t).ToList();
        Assert.Equal((types[0], types[^1]), TaskDataSet.RangeOf(PointFileFields.Type));
        Assert.Equal(types.Count, types[^1] - types[0] + 1); // no gap, so "from 1 to 11" names exactly the defined types
    }

    [Fact]
    public void The_ranges_of_TimeLog_positions_are_those_of_the_position_attributes()
    {
        for (var status = 0; status <= byte.MaxValue; status++)
        {
            Assert.Equal(IsoPositionStatusConverter.IsDefined((IsoPositionStatus)status), TimeLogFormat.IsStatus((byte)status));
        }

        foreach (var attribute in new[] { "E", "F" })
        {
            var dop = Attribute<IsoPosition>(attribute);
            Assert.True(TimeLogFormat.IsDop(dop.Min) && TimeLogFormat.IsDop(dop.Max));
            Assert.False(TimeLogFormat.IsDop(dop.Min - 0.01) || TimeLogFormat.IsDop(dop.Max + 0.01));
        }

        var satellites = Attribute<IsoPosition>("G");
        Assert.True(TimeLogFormat.IsSatellites((byte)satellites.Min) && TimeLogFormat.IsSatellites((byte)satellites.Max));
        Assert.False(TimeLogFormat.IsSatellites((byte)(satellites.Max + 1)));

        AssertRange(Attribute<IsoPosition>("A"), TimeLogFormat.IsLatitude, 1e-9);
        AssertRange(Attribute<IsoPosition>("B"), TimeLogFormat.IsLongitude, 1e-9);
        AssertRange(Attribute<IsoPosition>("C"), m => TimeLogFormat.IsAltitude((long)m), 1);
        AssertRange(Attribute<IsoPosition>("H"), TimeLogFormat.IsGpsTime);
        AssertRange(Attribute<IsoPosition>("I"), TimeLogFormat.IsGpsDate);
    }

    [Fact]
    public void The_ranges_of_point_file_values_fit_their_fields()
    {
        foreach (var (field, _, size) in PointFileFormat.Layout)
        {
            // Latitude and longitude are stored in 10⁻¹⁶ degrees, accuracies in millimetres; all but those signed fields are unsigned.
            var (scale, signed) = field switch
            {
                PointFileFields.Latitude or PointFileFields.Longitude => (1e16, true),
                PointFileFields.Height => (1.0, true),
                PointFileFields.HorizontalAccuracy or PointFileFields.VerticalAccuracy => (1000.0, false),
                _ => (1.0, false),
            };
            var bits = (8 * size) - (signed ? 1 : 0);
            var (minimum, maximum) = TaskDataSet.RangeOf(field);
            Assert.True(maximum * scale <= Math.Pow(2, bits) - 1, $"{field} up to {maximum} does not fit {size} bytes");
            Assert.True(minimum * scale >= (signed ? -Math.Pow(2, bits) : 0), $"{field} from {minimum} does not fit {size} bytes");
        }
    }

    private static void AssertRange(IsoAttrAttribute attribute, Func<double, bool> isInRange, double step)
    {
        Assert.True(isInRange(attribute.Min) && isInRange(attribute.Max));
        Assert.False(isInRange(attribute.Min - step) || isInRange(attribute.Max + step));
    }

    private static void AssertRange(IsoAttrAttribute attribute, Func<long, bool> isInRange)
    {
        AssertWhole(attribute);
        Assert.True(isInRange((long)attribute.Min) && isInRange((long)attribute.Max));
        Assert.False(isInRange((long)attribute.Min - 1) || isInRange((long)attribute.Max + 1));
    }

    private static void AssertWhole(IsoAttrAttribute attribute) =>
        Assert.True(Math.Floor(attribute.Min) == attribute.Min && Math.Floor(attribute.Max) == attribute.Max, $"{attribute.Name} has a fractional bound");

    private static IsoAttrAttribute Attribute<T>(string name) => Assert.Single(AttributesOf<T>(), a => a.Name == name);

    private static IsoAttrAttribute[] AttributesOf<T>() =>
        [.. typeof(T).GetProperties().Select(p => p.GetCustomAttribute<IsoAttrAttribute>()).OfType<IsoAttrAttribute>()];
}
