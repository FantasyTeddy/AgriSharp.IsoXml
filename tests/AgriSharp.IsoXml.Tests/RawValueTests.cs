using System;
using System.Globalization;
using AgriSharp.IsoXml.DataDictionary;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Tests;

/// <summary>From a presented or physical value back to the raw value a file holds.</summary>
public class RawValueTests
{
    [Theory]
    [InlineData(0, 1.0, 150.4, 150)]
    [InlineData(0, 1.0, 150.5, 151)]
    [InlineData(0, 1.0, -150.5, -151)]
    [InlineData(0, 1.0, 151.5, 152)]
    [InlineData(0, 0.5, 150.3, 301)]
    [InlineData(-100, 0.5, 25.0, 150)]
    [InlineData(0, 0.01, 1.23, 123)]
    [InlineData(0, 0.01, 1.005, 101)]
    [InlineData(0, 0.1, 0.3, 3)]
    [InlineData(0, 0.0001, 150.55, 1505500)]
    public void The_raw_value_is_the_nearest_with_halves_away_from_zero(int offset, double scale, double value, int raw)
    {
        Assert.Equal(raw, RawOf(new IsoValuePresentation { Offset = offset, Scale = scale }, value));
        Assert.Equal(raw, RawOf(new IsoDeviceValuePresentation { Offset = offset, Scale = scale }, value));
    }

    [Theory]
    [InlineData(0.0001)]
    [InlineData(0.001)]
    [InlineData(0.01)]
    [InlineData(0.1)]
    [InlineData(0.5)]
    [InlineData(1.7)]
    [InlineData(0.000000001)]
    public void Every_presented_raw_value_gives_itself_back(double scale)
    {
        var presentation = new IsoValuePresentation { Offset = -3, Scale = scale };
        var random = new Random(42);
        for (var i = 0; i < 20_000; i++)
        {
            var raw = i < 10_000 ? i - 5_000 : random.Next(-1_000_000_000, 1_000_000_000);
            Assert.Equal(raw, presentation.GetRawValue(presentation.GetDisplayValue(raw)!.Value));
        }
    }

    [Fact]
    public void No_raw_value_without_a_usable_presentation_or_outside_int()
    {
        Assert.Null(new IsoValuePresentation { Scale = 1 }.GetRawValue(5));
        Assert.Null(new IsoValuePresentation { Offset = 0 }.GetRawValue(5));
        var presentation = new IsoValuePresentation { Offset = 0, Scale = 1 };
        Assert.Equal(int.MaxValue, presentation.GetRawValue(int.MaxValue));
        Assert.Equal(int.MinValue, presentation.GetRawValue(int.MinValue));
        Assert.Null(presentation.GetRawValue(int.MaxValue + 1.0));
        Assert.Null(presentation.GetRawValue(int.MinValue - 1.0));
        Assert.Null(presentation.GetRawValue(1e30));
        Assert.Null(presentation.GetRawValue(double.NaN));
        Assert.Null(presentation.GetRawValue(double.PositiveInfinity));
        Assert.Null(new IsoValuePresentation { Offset = 0, Scale = 1e-9 }.GetRawValue(1e20));
        Assert.Equal(1, new IsoValuePresentation { Offset = 0, Scale = 1e30 }.GetRawValue(1e30));
        Assert.Equal(10_000_000, new IsoValuePresentation { Offset = 0, Scale = 1.23456789e-27 }.GetRawValue(1.23456789e-20));
    }

    [Theory]
    [InlineData(int.MinValue, -1.0, int.MaxValue)]
    [InlineData(int.MaxValue, 0.0, -int.MaxValue)]
    [InlineData(-3, -0.0, 3)]
    [InlineData(0, -0.5, -1)]
    public void Offsets_at_the_ends_of_int_and_signed_halves_are_handled(int offset, double value, int raw) =>
        Assert.Equal(raw, new IsoValuePresentation { Offset = offset, Scale = 1 }.GetRawValue(value));

    [Fact]
    public void A_dictionary_entry_divides_by_its_resolution()
    {
        var rate = new DdiEntry(new IsoDdi(1), "Rate") { Resolution = 0.01 };

        Assert.Equal(15050, rate.GetRawValue(150.5));
        Assert.Equal(1, rate.GetRawValue(0.005));
        Assert.Equal(150.5, rate.GetScaledValue(rate.GetRawValue(150.5)!.Value)!.Value, 9);
        Assert.Null(new DdiEntry(new IsoDdi(1), "Rate").GetRawValue(150.5));
        Assert.Null(new DdiEntry(new IsoDdi(1), "Rate") { Resolution = 0 }.GetRawValue(150.5));
    }

    [Theory]
    [InlineData(0.01, "1.23", true)]
    [InlineData(0.01, "1.235", false)]
    [InlineData(0.5, "150.3", false)]
    [InlineData(0.5, "150.5", true)]
    [InlineData(0.1, "0.3", true)]
    public void Only_values_that_can_be_stored_as_they_are_are_accepted(double scale, string typed, bool accepted)
    {
        var presentation = new IsoValuePresentation { Offset = 0, Scale = scale, NumberOfDecimals = 2, UnitDesignator = "l/ha" };
        var value = double.Parse(typed, CultureInfo.InvariantCulture);

        // As grids.md shows it.
        bool exact = presentation.GetRawValue(value) is int raw
            && presentation.GetDisplayValue(raw)!.Value.ToString("G15", CultureInfo.InvariantCulture)
                == value.ToString("G15", CultureInfo.InvariantCulture);

        Assert.Equal(accepted, exact);
    }

    // Through the interface, as code that takes either presentation calls it.
    private static int? RawOf(IIsoValuePresentation presentation, double value) => presentation.GetRawValue(value);

    [Theory]
    [InlineData(1e-29, 1.5e-29, 2)]
    [InlineData(1e-29, 2.4e-29, 2)]
    [InlineData(1e30, 1.5e30, 2)]
    [InlineData(1e30, -2.5e30, -3)]
    public void A_resolution_beyond_decimal_still_rounds(double resolution, double value, int expected)
    {
        Assert.Equal(expected, new DdiEntry(new IsoDdi(1), "Rate") { Resolution = resolution }.GetRawValue(value));
    }
}
