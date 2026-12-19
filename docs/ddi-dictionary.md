# DDI data dictionary

A DDI (data dictionary identifier) is the number of an entry of the ISO 11783-11 data dictionary, such as `0074`.
Process data, TimeLog values and grid values name their meaning by DDI. In the model, a DDI is an `IsoDdi`
(namespace `AgriSharp.IsoXml.Model`). The dictionary types are in the `AgriSharp.IsoXml.DataDictionary` namespace.

The library ships no dictionary data: the data dictionary is published by ISO under copyright. To look up DDIs, load
the export that isobus.net publishes.

## Loading the isobus.net export

Download the complete export of the data dictionary in TXT format from isobus.net, then load it:

```csharp
using AgriSharp.IsoXml.DataDictionary;

using var stream = File.OpenRead("export.txt");
var loaded = await DdiDictionary.LoadIsobusNetExportAsync(stream);
foreach (var diagnostic in loaded.Diagnostics)
{
    Console.WriteLine(diagnostic);
}

DdiDictionary ddis = loaded.Dictionary;
```

The stream must be UTF-8 and is left open. The format of the export is not specified; the reader follows the export
as published. Problems are reported as warnings (ISOX6001 to ISOX6004): a field that cannot be read is left empty, an
entry without a readable DDI is skipped, and of a DDI listed twice the first entry is kept. A stream without any
`DD Entity` block throws `IsoXmlFormatException`.

`ddis.Version` is the version of the data, e.g. `2026101901`, if known. `ddis.Entries` lists the entries, ordered by
DDI.

## Finding an entry

```csharp
DdiEntry? entry = ddis.Find(new IsoDdi(0x0074));
if (entry is not null)
{
    Console.WriteLine($"{entry.Name} in {entry.UnitSymbol}, resolution {entry.Resolution}");
}
```

`Find` returns `null` for a DDI the dictionary does not list, for proprietary DDIs and for the reserved DDI `FFFF`.

A `DdiEntry` has:

| Member | Meaning |
|---|---|
| `Ddi`, `Name` | The DDI and its name, e.g. `Actual Working Width` |
| `Definition`, `Comment` | The texts of the dictionary |
| `UnitSymbol`, `UnitName` | The unit, e.g. `mm` and `Length`, as the dictionary writes it, including `n.a.` and `not defined` for `UnitSymbol` |
| `Resolution` | The value of one raw unit in `UnitSymbol`, e.g. 0.01; `null` if not known |
| `RawMinimum`, `RawMaximum` | The range of raw values, if stated |
| `DeviceClasses` | The device classes that typically use the DDI |
| `Status` | The status in the dictionary, e.g. `ISO-Published` |

## Scaling raw values

`GetScaledValue` returns raw × `Resolution`, the physical value in `UnitSymbol`:

```csharp
double? physical = entry.GetScaledValue(raw);   // null if the resolution is unknown or not positive
```

This value does not depend on the device. The value a device presents, in its own unit and scale, comes from its
value presentation: `IsoDeviceValuePresentation.GetDisplayValue` (see [TimeLogs](timelogs.md)).

`GetRawValue` goes the other way, from a physical value in `UnitSymbol` to the nearest raw value, an exact half away
from zero, as a value presentation's `GetRawValue` rounds (see [Entering a value](grids.md#entering-a-value)). It does
not check `RawMinimum` and `RawMaximum`; compare with them if the dictionary states them:

```csharp
int? raw = entry.GetRawValue(15.05);   // 1505 for a resolution of 0.01; null if unknown or outside 32 bits
```

## Proprietary DDIs

DDIs from `E000` to `FFFE` are the range manufacturers define themselves; `IsoDdi.IsProprietary` tells whether a
DDI is in it. Their meaning depends on the device's manufacturer. `IsoDdi.IsReserved` is true for `FFFF`.

`DdiDictionary` answers standard DDIs only. For proprietary DDIs, or entries from another source, implement
`IDdiDictionary` and chain it with `DdiDictionary.Combine`. A lookup asks each dictionary in turn and returns the
first entry found.

```csharp
sealed class VendorDdis : IDdiDictionary
{
    public DdiEntry? Find(IsoDdi ddi, IsoDevice? device = null) =>
        ddi.Value == 0xE001 && device?.ClientName.ManufacturerCode == 123
            ? new DdiEntry(ddi, "Vendor value") { UnitSymbol = "mm", Resolution = 1 }
            : null;
}

IDdiDictionary all = DdiDictionary.Combine(ddis, new VendorDdis());
DdiEntry? vendorEntry = all.Find(new IsoDdi(0xE001), device);   // device: the IsoDevice that logs the value
```

Pass the device that uses the DDI so that an implementation can tell manufacturers apart, e.g. by
`IsoName.ManufacturerCode` of `IsoDevice.ClientName`. `DdiDictionary` itself ignores the device.

The isobus.net export lists the proprietary range as one entry (`DD Entity: 57344 65534`). It is not an entry of
one DDI, and the reader leaves it out.
