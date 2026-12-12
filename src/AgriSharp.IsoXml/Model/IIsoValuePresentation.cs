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
}
