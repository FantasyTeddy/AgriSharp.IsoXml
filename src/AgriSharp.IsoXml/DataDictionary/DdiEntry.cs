using System;
using System.Collections.Generic;
using AgriSharp.IsoXml.Internal;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.DataDictionary;

/// <summary>
/// An entry of the ISO 11783-11 data dictionary: what a DDI stands for, its unit and the value of one raw unit. Entries
/// come from <see cref="DdiDictionary.LoadIsobusNetExportAsync"/>, or are created for proprietary DDIs.
/// </summary>
/// <remarks>The library ships no dictionary data: the data dictionary is published by ISO under copyright.</remarks>
public sealed class DdiEntry
{
    private readonly IReadOnlyList<DdiDeviceClass> _deviceClasses = Array.Empty<DdiDeviceClass>();

    /// <summary>Creates an entry.</summary>
    /// <param name="ddi">The DDI.</param>
    /// <param name="name">The name, e.g. <c>Actual Working Width</c>.</param>
    public DdiEntry(IsoDdi ddi, string name)
    {
        Guard.NotNull(name);
        Ddi = ddi;
        Name = name;
    }

    /// <summary>The DDI.</summary>
    public IsoDdi Ddi { get; }

    /// <summary>The name, e.g. <c>Actual Working Width</c>.</summary>
    public string Name { get; }

    /// <summary>The definition text.</summary>
    public string? Definition { get; init; }

    /// <summary>The comment text.</summary>
    public string? Comment { get; init; }

    /// <summary>The unit symbol, e.g. <c>mm</c>, as the dictionary writes it (also <c>n.a.</c> or <c>not defined</c>).</summary>
    public string? UnitSymbol { get; init; }

    /// <summary>The description of the unit, e.g. <c>Length</c>.</summary>
    public string? UnitName { get; init; }

    /// <summary>
    /// The value of one raw unit in <see cref="UnitSymbol"/>, e.g. 0.01; <see langword="null"/> if not known. The
    /// export states 0 for the proprietary range and the reserved DDI.
    /// </summary>
    public double? Resolution { get; init; }

    /// <summary>The smallest raw value (the dictionary's <c>CANBus Range</c>), if stated.</summary>
    public long? RawMinimum { get; init; }

    /// <summary>The largest raw value (the dictionary's <c>CANBus Range</c>), if stated.</summary>
    public long? RawMaximum { get; init; }

    /// <summary>The device classes that typically use the DDI; empty if none is assigned.</summary>
    /// <remarks>The entry keeps a copy of the list it is given.</remarks>
    public IReadOnlyList<DdiDeviceClass> DeviceClasses
    {
        get => _deviceClasses;
        init
        {
            Guard.NotNull(value);
            var copy = new DdiDeviceClass[value.Count];
            for (var i = 0; i < copy.Length; i++)
            {
                copy[i] = value[i] ?? throw new ArgumentException("The list holds null.", nameof(value));
            }

            _deviceClasses = Array.AsReadOnly(copy);
        }
    }

    /// <summary>The status in the dictionary, e.g. <c>ISO-Published</c> or <c>New Request Submitted</c>.</summary>
    public string? Status { get; init; }

    /// <summary>
    /// Returns the physical value of a raw value: <paramref name="raw"/> × <see cref="Resolution"/>, in
    /// <see cref="UnitSymbol"/>.
    /// </summary>
    /// <remarks>
    /// This is the value in the dictionary's unit. The value a device presents, in its own unit and scale, comes from
    /// its value presentation: <see cref="IsoDeviceValuePresentation.GetDisplayValue"/>.
    /// </remarks>
    /// <returns>The value, or <see langword="null"/> if the resolution is unknown or not positive.</returns>
    public double? GetScaledValue(long raw) => Resolution is > 0 and var resolution ? raw * resolution : null;

    /// <inheritdoc/>
    public override string ToString() => Ddi.ToString() + " " + Name;
}

/// <summary>A device class that typically uses a DDI, as the data dictionary lists it, e.g. 6 <c>Sprayers</c>.</summary>
public sealed class DdiDeviceClass
{
    /// <summary>Creates a device class.</summary>
    public DdiDeviceClass(int number, string name)
    {
        Guard.NotNull(name);
        Number = number;
        Name = name;
    }

    /// <summary>The number of the device class.</summary>
    public int Number { get; }

    /// <summary>The name of the device class.</summary>
    public string Name { get; }

    /// <inheritdoc/>
    public override string ToString() => Number.ToString(System.Globalization.CultureInfo.InvariantCulture) + " - " + Name;
}
