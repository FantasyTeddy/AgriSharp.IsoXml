namespace AgriSharp.IsoXml.Model;

/// <summary>
/// A value presentation: how to show a raw value, with an offset, a scale, a number of decimals and a unit. The task
/// data's (<see cref="IsoValuePresentation"/>, <c>VPN</c>) and a device's (<see cref="IsoDeviceValuePresentation"/>,
/// <c>DVP</c>) have the same attributes, so code that shows a value can take either.
/// </summary>
/// <remarks>
/// ISO 11783-10 (Annex D.25) states the formula of <see cref="GetDisplayValue"/> for a device's value presentation;
/// for the task data's, the library follows an implementation (see <see cref="IsoValuePresentation.GetDisplayValue"/>).
/// A value in the data dictionary's unit, which does not depend on the file, comes from
/// <see cref="DataDictionary.DdiEntry.GetScaledValue"/> instead; the dictionary gives a resolution and a unit, but no
/// number of decimals.
/// </remarks>
public interface IIsoValuePresentation
{
    /// <summary>
    /// The offset added to the raw value; 0 if it is missing, so check <see cref="GetDisplayValue"/> for
    /// <see langword="null"/> to tell.
    /// </summary>
    int Offset { get; }

    /// <summary>The scale the raw value plus the offset is multiplied by; 0 if it is missing.</summary>
    double Scale { get; }

    /// <summary>
    /// The number of decimals to show; 0 if it is missing. The schema allows 0 to 7, but a file may state more, which
    /// loading reports and keeps; <c>Math.Round</c> throws for more than 15.
    /// </summary>
    byte NumberOfDecimals { get; }

    /// <summary>The unit to show, e.g. <c>l/ha</c>, or <see langword="null"/> if none is given.</summary>
    string? UnitDesignator { get; }

    /// <summary>
    /// Returns a raw value as it is presented: (<paramref name="raw"/> + <see cref="Offset"/>) × <see cref="Scale"/>;
    /// round it to <see cref="NumberOfDecimals"/> decimals when showing it, with the unit <see cref="UnitDesignator"/>.
    /// The value returned is not rounded.
    /// </summary>
    /// <returns>
    /// The value, or <see langword="null"/> if the offset or scale is missing or invalid, or the scale is not positive.
    /// </returns>
    double? GetDisplayValue(long raw);

    /// <summary>
    /// Returns the raw value that presents as <paramref name="displayValue"/>: <paramref name="displayValue"/> /
    /// <see cref="Scale"/> − <see cref="Offset"/>, to the nearest whole number, e.g. for a rate typed by a user or
    /// computed for a grid cell.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The value and the scale count as written, to 15 significant digits, so 1.005 with a scale of 0.01 is the half
    /// 100.5, not the 100.49999… that double arithmetic gives. An exact half of the raw value goes away from zero: with
    /// no offset, 150.5 gives 151 and −150.5 gives −151. ISO 11783-10 states only the presenting direction, for a
    /// device's value presentation (Annex D.25); this direction and its rounding are the library's.
    /// </para>
    /// <para>
    /// A value between two raw values is rounded. To accept only values that can be stored as they are, compare
    /// <see cref="GetDisplayValue"/> of the result with the value allowing for floating-point error, e.g. both
    /// formatted with 15 significant digits (see the library's guide on grids, "Entering a value").
    /// </para>
    /// </remarks>
    /// <param name="displayValue">The value as presented, in <see cref="UnitDesignator"/>.</param>
    /// <returns>
    /// The raw value, or <see langword="null"/> if the offset or scale is missing or invalid, the scale is not
    /// positive, <paramref name="displayValue"/> is not finite, or the raw value is outside the range of
    /// <see cref="int"/>, the type of every raw value in the model, such as process data values, grid cell values and
    /// TimeLog values.
    /// </returns>
    int? GetRawValue(double displayValue);
}
