using System;
using AgriSharp.IsoXml.Geometry;

namespace AgriSharp.IsoXml.Tests;

/// <summary>The metres of a degree on the WGS 84 ellipsoid.</summary>
public class MetresPerDegreeTests
{
    // The series expansion for WGS 84 (e.g. in the "Latitude" article of Wikipedia), an independent way to the same
    // lengths, within centimetres.
    [Theory]
    [InlineData(0)]
    [InlineData(15)]
    [InlineData(30)]
    [InlineData(45)]
    [InlineData(55)]
    [InlineData(60)]
    [InlineData(75)]
    [InlineData(89)]
    [InlineData(-45)]
    public void A_degree_has_the_length_of_the_series(double latitude)
    {
        var φ = latitude * Math.PI / 180;
        var north = 111_132.954 - (559.822 * Math.Cos(2 * φ)) + (1.175 * Math.Cos(4 * φ));
        var east = (111_412.84 * Math.Cos(φ)) - (93.5 * Math.Cos(3 * φ)) + (0.118 * Math.Cos(5 * φ));

        Assert.Equal(north, GeoMeasure.MetresPerDegreeNorth(latitude), 0.05);
        Assert.Equal(east, GeoMeasure.MetresPerDegreeEast(latitude), 0.05);
    }

    [Fact]
    public void A_degree_east_has_no_length_at_the_poles()
    {
        Assert.Equal(0, GeoMeasure.MetresPerDegreeEast(90));
        Assert.Equal(0, GeoMeasure.MetresPerDegreeEast(-90));
        Assert.Equal(111_694, GeoMeasure.MetresPerDegreeNorth(90), 1.0);   // 111,132.954 + 559.822 + 1.175
        Assert.Equal(GeoMeasure.MetresPerDegreeNorth(90), GeoMeasure.MetresPerDegreeNorth(-90));
        Assert.Equal(GeoMeasure.MetresPerDegreeEast(0), GeoMeasure.MetresPerDegreeEast(-0.0));
        Assert.Equal(110_574, GeoMeasure.MetresPerDegreeNorth(0), 1.0);
    }

    [Theory]
    [InlineData(47.5)]
    [InlineData(-33.9)]
    [InlineData(0)]
    public void Small_steps_measure_as_the_lengths_say(double latitude)
    {
        const double Step = 0.001;

        var northwards = GeoMeasure.Length(new[]
        {
            new GeoPosition(latitude - (Step / 2), 8), new GeoPosition(latitude + (Step / 2), 8),
        });
        var eastwards = GeoMeasure.Length(new[] { new GeoPosition(latitude, 8), new GeoPosition(latitude, 8 + Step) });

        Assert.Equal(northwards, GeoMeasure.MetresPerDegreeNorth(latitude) * Step, 1e-6);
        Assert.Equal(eastwards, GeoMeasure.MetresPerDegreeEast(latitude) * Step, 1e-6);
    }

    [Fact]
    public void The_guide_figures_hold()
    {
        var north = GeoMeasure.MetresPerDegreeNorth(47.5);
        var east = GeoMeasure.MetresPerDegreeEast(47.5);

        Assert.Equal(0.0000899, 10 / north, 1e-7);
        Assert.Equal(0.0001327, 10 / east, 1e-7);
    }

    [Theory]
    [InlineData(90.0001)]
    [InlineData(-91)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void A_latitude_outside_the_earth_is_refused(double latitude)
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => GeoMeasure.MetresPerDegreeNorth(latitude));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => GeoMeasure.MetresPerDegreeEast(latitude));
    }
}
