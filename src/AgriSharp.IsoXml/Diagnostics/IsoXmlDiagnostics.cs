using System;
using System.Reflection;

namespace AgriSharp.IsoXml.Diagnostics;

/// <summary>
/// The catalog of built-in diagnostics. IDs are grouped by category:
/// <c>ISOX1xxx</c> structure, <c>ISOX2xxx</c> references, <c>ISOX3xxx</c> semantics,
/// <c>ISOX4xxx</c> compatibility (none yet), <c>ISOX5xxx</c> the files of a set, <c>ISOX6xxx</c> the DDI data
/// dictionary, <c>ISOX7xxx</c> conversion.
/// </summary>
public static class IsoXmlDiagnostics
{
    /// <summary>The documentation of the built-in diagnostics, at the version of this build.</summary>
    private static readonly string DocsUrl = DocsUrlFor(
        typeof(IsoXmlDiagnostics).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion);

    /// <summary>
    /// ISOX1001: an attribute value cannot be parsed as its type. The raw text is kept and written again. Reported
    /// where it is read, and while the text is kept, on every save and by <see cref="TaskDataSet.ValidateAsync"/>; a
    /// strict save (<see cref="SaveOptions.Strict"/>) refuses it. Setting the property replaces the text.
    /// </summary>
    /// <remarks>Arguments: {0} the value as written, {1} the attribute: the class and property name, then the element code and attribute name in parentheses, e.g. <c>IsoTask.Status (TSK.G)</c>, {2} the type expected, as text (a schema type name such as <c>unsignedShort</c>, or a description of the value).</remarks>
    public static DiagnosticDescriptor InvalidAttributeValue { get; } = BuiltIn(
        "ISOX1001",
        "Invalid attribute value",
        "The value '{0}' of {1} is not a valid {2}; the original text is kept",
        DiagnosticSeverity.Error,
        DiagnosticCategory.Structure);

    /// <summary>
    /// ISOX1002: an enumeration value that the standard does not define. Reported where it is read, on every save and
    /// by <see cref="TaskDataSet.ValidateAsync"/>, also for a value set in code. The value is kept.
    /// </summary>
    /// <remarks>Arguments: {0} the value as written, {1} the attribute, e.g. <c>IsoTask.Status (TSK.G)</c>.</remarks>
    public static DiagnosticDescriptor UndefinedEnumValue { get; } = BuiltIn(
        "ISOX1002",
        "Undefined enumeration value",
        "The value '{0}' of {1} is not defined by the standard; it is kept as is",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.Structure);

    /// <summary>ISOX1003: an attribute that the standard does not define, e.g. proprietary data. It is preserved.</summary>
    /// <remarks>Arguments: {0} the attribute's name as written, {1} the element code.</remarks>
    public static DiagnosticDescriptor UnknownAttribute { get; } = BuiltIn(
        "ISOX1003",
        "Unknown attribute",
        "Unknown attribute '{0}' on element {1} is preserved",
        DiagnosticSeverity.Info,
        DiagnosticCategory.Structure,
        loadOnly: true);

    /// <summary>ISOX1004: an element that the standard does not define here, e.g. proprietary data. It is preserved.</summary>
    /// <remarks>Arguments: {0} the element's name as written, {1} the code of the element it is in.</remarks>
    public static DiagnosticDescriptor UnknownElement { get; } = BuiltIn(
        "ISOX1004",
        "Unknown element",
        "Unknown element '{0}' in {1} is preserved",
        DiagnosticSeverity.Info,
        DiagnosticCategory.Structure,
        loadOnly: true);

    /// <summary>ISOX1005: a required attribute has no value.</summary>
    /// <remarks>Arguments: {0} the attribute: the class and property name, then the element code and attribute name in parentheses, e.g. <c>IsoTask.Status (TSK.G)</c>.</remarks>
    public static DiagnosticDescriptor MissingRequiredAttribute { get; } = BuiltIn(
        "ISOX1005",
        "Missing required attribute",
        "Required attribute {0} has no value",
        DiagnosticSeverity.Error,
        DiagnosticCategory.Structure);

    /// <summary>
    /// ISOX1006: an element, attribute or value does not exist in the target version. Reported on every save and by
    /// <see cref="TaskDataSet.ValidateAsync"/>, for the version the set is written in; loading does not report it, so a
    /// file can load with <see cref="LoadOptions.Strict"/> and then fail a strict save.
    /// </summary>
    /// <remarks>Arguments: {0} what is not defined (an element, attribute or value, as text), {1} the version, {2} the version that introduced it.</remarks>
    public static DiagnosticDescriptor NotDefinedInVersion { get; } = BuiltIn(
        "ISOX1006",
        "Not defined in this version",
        "{0} is not defined in ISOXML version {1} (introduced in version {2})",
        DiagnosticSeverity.Error,
        DiagnosticCategory.Structure);

    /// <summary>
    /// ISOX1007: a point has no readable position: its latitude or longitude is missing, invalid, or empty without a
    /// binary point file that holds it. Reported by <see cref="TaskDataSet.ReadPointsAsync"/> and
    /// <see cref="TaskDataSet.ReadRegionAsync"/>, which leave the point out, and by <see cref="TaskDataSet.ConvertAsync"/>
    /// and <see cref="TaskDataSet.PreviewConversionAsync"/> when converting to version 3, for point lists that name a
    /// binary point file. <see cref="TaskDataSet.ValidateAsync"/> reports the missing or invalid attribute itself.
    /// </summary>
    /// <remarks>Arguments: {0} the point (code and ID), {1} the value it lacks: <see cref="Model.PointFileFields.Latitude"/> or <see cref="Model.PointFileFields.Longitude"/>.</remarks>
    public static DiagnosticDescriptor PointWithoutPosition { get; } = BuiltIn(
        "ISOX1007",
        "Point without position",
        "{0} has no readable {1} and is left out, with the points of its file if it names one",
        DiagnosticSeverity.Error,
        DiagnosticCategory.Structure);

    /// <summary>
    /// ISOX1008: a point names a binary point file but writes no attribute empty, so what the file holds is unknown.
    /// Reported by <see cref="TaskDataSet.ReadPointsAsync"/> and <see cref="TaskDataSet.ReadRegionAsync"/>, which leave
    /// the point and the points of its file out, by <see cref="TaskDataSet.ValidateAsync"/> for every such point,
    /// and by <see cref="TaskDataSet.ConvertAsync"/> and <see cref="TaskDataSet.PreviewConversionAsync"/> when
    /// converting to version 3, for point lists that name a binary point file.
    /// </summary>
    /// <remarks>Arguments: {0} the point (code and ID), {1} the name of the point file.</remarks>
    public static DiagnosticDescriptor PointFileLayoutUnknown { get; } = BuiltIn(
        "ISOX1008",
        "Point file layout unknown",
        "{0} names the point file '{1}' but writes no attribute empty, so what the file holds is unknown; the point and the points of its file are left out",
        DiagnosticSeverity.Error,
        DiagnosticCategory.Structure);

    /// <summary>
    /// ISOX1009: a value does not exist any more in the target version. Reported on every save and by
    /// <see cref="TaskDataSet.ValidateAsync"/>, for the version the set is written in; loading does not report it.
    /// </summary>
    /// <remarks>Arguments: {0} what is not defined (an element, attribute or value, as text), {1} the version, {2} the last version that defines it.</remarks>
    public static DiagnosticDescriptor RemovedInVersion { get; } = BuiltIn(
        "ISOX1009",
        "Removed in this version",
        "{0} is not defined in ISOXML version {1} (only up to version {2})",
        DiagnosticSeverity.Error,
        DiagnosticCategory.Structure);

    /// <summary>
    /// ISOX1010: a number is outside the range the schema allows, e.g. a latitude of 95 or a colour of 255. Numbers are
    /// compared in the unit of the file (a duration in its seconds or milliseconds, a GPS date in days since
    /// 1980-01-01), which the message names; a decimal is checked as it is written: rounded to its fraction digits,
    /// unless a save keeps the text that was read (without Normalize). The ranges of version 4 apply; where version 3
    /// allows less, the values it does not define are reported as not defined in the version on save. Reported when
    /// loading, on every save and by <see cref="TaskDataSet.ValidateAsync"/>; the value is kept and written.
    /// </summary>
    /// <remarks>Arguments: {0} the attribute, e.g. <c>IsoTask.Status (TSK.G)</c>, {1} the value, {2} and {3} the smallest and largest value allowed, {4} the unit in parentheses after a space, or empty.</remarks>
    public static DiagnosticDescriptor ValueOutOfRange { get; } = BuiltIn(
        "ISOX1010",
        "Value out of range",
        "The value {1} of {0} is out of range; the schema allows {2} to {3}{4}",
        DiagnosticSeverity.Error,
        DiagnosticCategory.Structure);

    /// <summary>
    /// ISOX1011: a text is longer than the schema allows, counted in characters. Reported when loading, on every save
    /// and by <see cref="TaskDataSet.ValidateAsync"/>; the text is kept and written.
    /// </summary>
    /// <remarks>Arguments: {0} the attribute, e.g. <c>IsoTask.Status (TSK.G)</c>, {1} the number of characters, {2} the most allowed.</remarks>
    public static DiagnosticDescriptor TextTooLong { get; } = BuiltIn(
        "ISOX1011",
        "Text too long",
        "The value of {0} has {1} characters; the schema allows at most {2}",
        DiagnosticSeverity.Error,
        DiagnosticCategory.Structure);

    /// <summary>
    /// ISOX1012: a value does not match the schema's pattern, e.g. a TimeLog file name that is not <c>TLG</c> and five
    /// digits. Where the schema's type is an identifier (<c>xs:ID</c>), leading and trailing white space is ignored, as
    /// the schema does. Reported when loading, on every save and by <see cref="TaskDataSet.ValidateAsync"/>; the value is
    /// kept and written.
    /// </summary>
    /// <remarks>Arguments: {0} the attribute, e.g. <c>IsoTask.Status (TSK.G)</c>, {1} the value, {2} the schema's pattern.</remarks>
    public static DiagnosticDescriptor PatternMismatch { get; } = BuiltIn(
        "ISOX1012",
        "Value does not match pattern",
        "The value '{1}' of {0} does not match the schema's pattern {2}",
        DiagnosticSeverity.Error,
        DiagnosticCategory.Structure);

    /// <summary>
    /// ISOX1013: an element has fewer or more child elements of a kind than the version's schema allows, e.g. a line
    /// string without points (version 3 needs two). Reported when loading, on every save and by
    /// <see cref="TaskDataSet.ValidateAsync"/>; the children are kept and written.
    /// </summary>
    /// <remarks>Arguments: {0} the element code, {1} the number of children, {2} their code, {3} the limit broken (<see cref="ChildCountLimit"/>), {4} the version, {5} the limit.</remarks>
    public static DiagnosticDescriptor ChildCount { get; } = BuiltIn(
        "ISOX1013",
        "Child element count",
        "{0} has {1} {2} element(s); ISOXML version {4} allows {3}",
        DiagnosticSeverity.Error,
        DiagnosticCategory.Structure);

    /// <summary>
    /// ISOX2001: a reference points to an ID that does not exist. The ID is kept and written. Reported when loading, on
    /// every save and by <see cref="TaskDataSet.ValidateAsync"/>, also for references into an external file that is
    /// missing or cannot be read: its elements are not part of the set, even where the file itself is kept.
    /// </summary>
    /// <remarks>Arguments: {0} the attribute, e.g. <c>IsoTask.Status (TSK.G)</c>, {1} the ID referenced.</remarks>
    public static DiagnosticDescriptor UnresolvedReference { get; } = BuiltIn(
        "ISOX2001",
        "Unresolved reference",
        "{0} references '{1}', which does not exist",
        DiagnosticSeverity.Error,
        DiagnosticCategory.Reference);

    /// <summary>
    /// ISOX2002: two elements have the same ID. Reported when loading, on every save and by
    /// <see cref="TaskDataSet.ValidateAsync"/>, where IDs count as they are written: with
    /// <see cref="SaveOptions.Normalize"/>, <c>CTR1</c> and <c>CTR01</c> are the same ID, and a reference to the later
    /// element is read back as one to the first.
    /// </summary>
    /// <remarks>Arguments: {0} the ID.</remarks>
    public static DiagnosticDescriptor DuplicateId { get; } = BuiltIn(
        "ISOX2002",
        "Duplicate ID",
        "The ID '{0}' is used more than once; references resolve to the first element",
        DiagnosticSeverity.Error,
        DiagnosticCategory.Reference);

    /// <summary>
    /// ISOX2003: a reference points to an element of the wrong type. Reported when loading, on every save and by
    /// <see cref="TaskDataSet.ValidateAsync"/>.
    /// </summary>
    /// <remarks>Arguments: {0} the attribute, e.g. <c>IsoTask.Status (TSK.G)</c>, {1} the ID referenced, {2} the code of the element that has it, {3} the code expected.</remarks>
    public static DiagnosticDescriptor ReferenceTypeMismatch { get; } = BuiltIn(
        "ISOX2003",
        "Reference to wrong element type",
        "{0} references '{1}', which is a {2}, not a {3}",
        DiagnosticSeverity.Error,
        DiagnosticCategory.Reference);

    /// <summary>
    /// ISOX2004: a reference points to an element that has no ID yet. Reported on save and by
    /// <see cref="TaskDataSet.ValidateAsync"/>; nothing is written for it.
    /// </summary>
    /// <remarks>Arguments: {0} the attribute, e.g. <c>IsoTask.Status (TSK.G)</c>.</remarks>
    public static DiagnosticDescriptor ReferenceTargetWithoutId { get; } = BuiltIn(
        "ISOX2004",
        "Referenced element has no ID",
        "{0} references an element that has no ID",
        DiagnosticSeverity.Error,
        DiagnosticCategory.Reference);

    /// <summary>
    /// ISOX2005: two IDs are spelled differently but have the same number, e.g. <c>CTR1</c> and <c>CTR01</c>. Reported
    /// when loading, by <see cref="TaskDataSet.ValidateAsync"/> and on every save without
    /// <see cref="SaveOptions.Normalize"/> (which makes them one ID, ISOX2002).
    /// </summary>
    /// <remarks>Arguments: {0} and {1} the two IDs; references resolve to {1}.</remarks>
    public static DiagnosticDescriptor IdsDifferOnlyInSpelling { get; } = BuiltIn(
        "ISOX2005",
        "IDs differ only in spelling",
        "The IDs '{0}' and '{1}' have the same number; references that match only numerically resolve to '{1}'",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.Reference);

    /// <summary>
    /// ISOX2006: a reference matches an ID only numerically, e.g. <c>CTR01</c> referencing <c>CTR1</c>. It is resolved,
    /// but software that compares IDs as text would treat it as broken. Reported when loading, by
    /// <see cref="TaskDataSet.ValidateAsync"/> and on every save without <see cref="SaveOptions.Normalize"/>, which writes
    /// the target's spelling.
    /// </summary>
    /// <remarks>Arguments: {0} the attribute, e.g. <c>IsoTask.Status (TSK.G)</c>, {1} the ID as written, {2} the ID it matches.</remarks>
    public static DiagnosticDescriptor ReferenceMatchedNumerically { get; } = BuiltIn(
        "ISOX2006",
        "Reference matches only numerically",
        "{0} references '{1}', which matches '{2}' only numerically",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.Reference);

    /// <summary>
    /// ISOX2007: a reference by object ID within a device points to an object that does not exist. Reported by loading,
    /// validation and saving, and by <see cref="Model.IsoDevice.GetElementTree"/>.
    /// The schema does not define how object IDs link up; the rule follows implementations (isoxml-go, ISOv4Plugin).
    /// </summary>
    /// <remarks>Arguments: {0} the attribute, e.g. <c>IsoTask.Status (TSK.G)</c>, {1} the object ID, {2} the device (code and ID).</remarks>
    public static DiagnosticDescriptor UnresolvedObjectId { get; } = BuiltIn(
        "ISOX2007",
        "Unresolved object ID",
        "{0} references object ID {1}, which does not exist in {2}",
        DiagnosticSeverity.Error,
        DiagnosticCategory.Reference);

    /// <summary>
    /// ISOX2008: a reference by object ID within a device points to an object of the wrong type. Reported by loading,
    /// validation and saving, and by <see cref="Model.IsoDevice.GetElementTree"/>.
    /// The schema does not define how object IDs link up; the rule follows implementations (isoxml-go, ISOv4Plugin).
    /// </summary>
    /// <remarks>Arguments: {0} the attribute, e.g. <c>IsoTask.Status (TSK.G)</c>, {1} the object ID, {2} the device (code and ID), {3} the code of the object found, {4} the code expected (several separated by <c>/</c>).</remarks>
    public static DiagnosticDescriptor ObjectTypeMismatch { get; } = BuiltIn(
        "ISOX2008",
        "Reference to wrong object type",
        "{0} references object ID {1}, which in {2} is a {3}, not a {4}",
        DiagnosticSeverity.Error,
        DiagnosticCategory.Reference);

    /// <summary>
    /// ISOX2009: two objects of a device have the same object ID. The first object keeps it, taking the lists in the
    /// order device elements, properties, process data, value presentations. Reported by loading, validation and
    /// saving, and by <see cref="Model.IsoDevice.GetElementTree"/>.
    /// The schema does not define how object IDs link up; the rule follows implementations (isoxml-go, ISOv4Plugin).
    /// </summary>
    /// <remarks>Arguments: {0} the object ID, {1} the device (code and ID).</remarks>
    public static DiagnosticDescriptor DuplicateObjectId { get; } = BuiltIn(
        "ISOX2009",
        "Duplicate object ID",
        "The object ID {0} is used more than once in {1}; references resolve to the first object",
        DiagnosticSeverity.Error,
        DiagnosticCategory.Reference);

    /// <summary>
    /// ISOX2010: device elements whose parents form a cycle; reported once per cycle, at the element where the tree
    /// cuts it. Reported by loading, validation and saving, and by <see cref="Model.IsoDevice.GetElementTree"/>.
    /// The schema does not define how object IDs link up; the rule follows implementations (isoxml-go, ISOv4Plugin).
    /// </summary>
    /// <remarks>Arguments: {0} the device element (code and ID), {1} the device (code and ID).</remarks>
    public static DiagnosticDescriptor DeviceElementCycle { get; } = BuiltIn(
        "ISOX2010",
        "Device element cycle",
        "{0} closes a cycle of parent object IDs in {1}; the element tree treats it as a top-level element",
        DiagnosticSeverity.Error,
        DiagnosticCategory.Reference);

    /// <summary>
    /// ISOX2011: cells of a grid of type 1 name a treatment zone code that no zone of the task has; reported once per
    /// code. Reported by <see cref="TaskDataSet.ReadGridCellsAsync"/>.
    /// </summary>
    /// <remarks>Arguments: {0} the number of cells, {1} the zone code, {2} the task (code and ID), {3} and {4} the row and column of the first cell.</remarks>
    public static DiagnosticDescriptor GridCellZoneMissing { get; } = BuiltIn(
        "ISOX2011",
        "Grid cell names a missing treatment zone",
        "{0} cells name the treatment zone {1}, which {2} does not have; the first is at row {3}, column {4}",
        DiagnosticSeverity.Error,
        DiagnosticCategory.Reference);

    /// <summary>
    /// ISOX2012: several treatment zones of a task have the same code, so the code names none of them: cells of a grid
    /// of type 1 with it have no zone, and a grid of type 2 with it as template code cannot be read. Reported by
    /// <see cref="TaskDataSet.ReadGridCellsAsync"/>, and by <see cref="TaskDataSet.ValidateAsync"/> for tasks with grids; saving
    /// does not report it.
    /// </summary>
    /// <remarks>Arguments: {0} the zone code, {1} the task (code and ID).</remarks>
    public static DiagnosticDescriptor DuplicateTreatmentZoneCode { get; } = BuiltIn(
        "ISOX2012",
        "Duplicate treatment zone code",
        "The treatment zone code {0} is used more than once in {1}; grid cells with it name no zone",
        DiagnosticSeverity.Error,
        DiagnosticCategory.Reference);

    /// <summary>
    /// ISOX2013: a reference points to an element that is not part of the set being saved: it was removed from the set,
    /// or belongs to another set. The element's ID is written, so the saved reference names no element, or another one
    /// with the same ID. Reported on save and by <see cref="TaskDataSet.ValidateAsync"/>; add the element to the set or
    /// change the reference.
    /// </summary>
    /// <remarks>Arguments: {0} the attribute, e.g. <c>IsoTask.Status (TSK.G)</c>, {1} the code of the element referenced, {2} the ID written.</remarks>
    public static DiagnosticDescriptor ReferenceOutsideSet { get; } = BuiltIn(
        "ISOX2013",
        "Reference to an element outside the set",
        "{0} references the {1} '{2}', which is not part of the set (removed, or from another set); its ID is written",
        DiagnosticSeverity.Error,
        DiagnosticCategory.Reference);

    /// <summary>
    /// ISOX3001: a grid's binary file is not rows × columns × the size of a cell long (1 byte for grid type 1, 4 bytes per
    /// process data variable of the grid's treatment zone for grid type 2), so its cells cannot all be read, or bytes
    /// after them are not read. Reported by <see cref="TaskDataSet.ValidateAsync"/>, at the grid; reading the cells refuses a
    /// file that is too short and reports one that is too long (<see cref="GridFileTooLong"/>, at the file).
    /// </summary>
    /// <remarks>Arguments: {0} the grid file, {1} its length in bytes, {2} the rows, {3} the columns, {4} the bytes of a cell, {5} the length they need.</remarks>
    public static DiagnosticDescriptor GridFileSizeMismatch { get; } = BuiltIn(
        "ISOX3001",
        "Grid file size differs from layout",
        "The grid file '{0}' has {1} bytes; {2} rows × {3} columns of {4} bytes need {5}",
        DiagnosticSeverity.Error,
        DiagnosticCategory.Semantic);

    /// <summary>
    /// ISOX3002: a grid of type 1 is in a task without treatment zones, so its cells name zones that do not exist; or a
    /// grid of type 2 names no treatment zone, one its task does not have, or one without process data variables. Either
    /// way its cells hold no values that can be read. Reported by <see cref="TaskDataSet.ValidateAsync"/>; reading the
    /// cells refuses a grid of type 2 and reports the zones a grid of type 1 names (<see cref="GridCellZoneMissing"/>). A
    /// zone code that several zones have is <see cref="DuplicateTreatmentZoneCode"/>.
    /// </summary>
    /// <remarks>Arguments: {0} the grid and its task (codes and ID), {1} the grid type, {2} the problem (<see cref="GridZoneProblem"/>), {3} the zone code, or <see langword="null"/> if the grid names none.</remarks>
    public static DiagnosticDescriptor GridZoneUnusable { get; } = BuiltIn(
        "ISOX3002",
        "Grid zone unusable",
        "{0} is of type {1}, but {2}, so its cells hold no values",
        DiagnosticSeverity.Error,
        DiagnosticCategory.Semantic);

    /// <summary>
    /// ISOX3003: a ring of a region (a line string of type <see cref="Model.IsoLineStringType.PolygonExterior"/> or
    /// <see cref="Model.IsoLineStringType.PolygonInterior"/>) has fewer than three different readable positions, so it
    /// encloses no area. Reported by <see cref="TaskDataSet.ReadRegionAsync"/>, which keeps the ring, and by
    /// <see cref="TaskDataSet.ValidateAsync"/> for the rings of every polygon.
    /// </summary>
    /// <remarks>Arguments: {0} the line string (code and ID), {1} the number of different positions.</remarks>
    public static DiagnosticDescriptor RingTooFewPositions { get; } = BuiltIn(
        "ISOX3003",
        "Ring of too few positions",
        "{0} is a ring of {1} different positions; it needs at least 3 to enclose an area",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.Semantic);

    /// <summary>
    /// ISOX3004: the area a partfield or polygon states differs by more than 1 % from the area of its rings on the WGS 84
    /// ellipsoid (<see cref="Geometry.GeoMeasure"/>): for a polygon, its own outer rings less its holes; for a
    /// partfield, those of all its <see cref="Model.IsoPolygonType.PartfieldBoundary"/> polygons, as
    /// <see cref="TaskDataSet.ReadRegionAsync"/> reads them. The standard says neither how the area is computed nor its
    /// unit; the exports of the implementations we know state it in square metres, within 0.1 %. A polygon that holds
    /// an outer ring whose hole lies in another polygon is compared without the hole. Reported by
    /// <see cref="TaskDataSet.ValidateAsync"/>; not for an element without rings, with a ring whose positions cannot all
    /// be read, or whose rings enclose no area.
    /// </summary>
    /// <remarks>
    /// Arguments: {0} the attribute and the element's ID, {1} the stated area, {2} the difference in percent of the
    /// computed area (positive when the stated area is larger), {3} the computed area, rounded to square metres.
    /// </remarks>
    public static DiagnosticDescriptor StatedAreaDiffers { get; } = BuiltIn(
        "ISOX3004",
        "Stated area differs from computed",
        "{0} is {1} m², {2:0.0' % more';0.0' % less'} than the {3:0} m² of its rings",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.Semantic);

    /// <summary>
    /// ISOX3005: a partfield or polygon states an area of 0, though its rings enclose an area. The standard gives 0 no
    /// special meaning; some writers we know (e.g. guidance-planning exports) state 0 when they do not know the area.
    /// Reported by <see cref="TaskDataSet.ValidateAsync"/>, with the computed area, under the same conditions as
    /// <see cref="StatedAreaDiffers"/>.
    /// </summary>
    /// <remarks>
    /// Arguments: {0} the attribute and the element's ID, {1} the computed area, rounded to square metres.
    /// </remarks>
    public static DiagnosticDescriptor StatedAreaZero { get; } = BuiltIn(
        "ISOX3005",
        "Stated area is 0",
        "{0} is 0, but its rings enclose {1:0} m²; some writers state 0 when they do not know the area",
        DiagnosticSeverity.Info,
        DiagnosticCategory.Semantic);

    /// <summary>
    /// ISOX3006: a task has more than one grid, though a task has at most one (ISO 11783-10, Annex D.27). Reported by
    /// <see cref="TaskDataSet.ValidateAsync"/> at each grid after the first; <see cref="TaskDataSet.SetGridCells"/>
    /// refuses to add a second one.
    /// </summary>
    /// <remarks>Arguments: {0} the grid, {1} the task (code and ID), {2} the number of its grids.</remarks>
    public static DiagnosticDescriptor TaskHasSeveralGrids { get; } = BuiltIn(
        "ISOX3006",
        "Task with more than one grid",
        "{0} is one of {2} grids of {1}; a task has at most one",
        DiagnosticSeverity.Error,
        DiagnosticCategory.Semantic);

    /// <summary>
    /// ISOX3007: the binary file of a grid is also named by another element, though each grid has a file of its own,
    /// whose name is unique in the set (ISO 11783-10, Annex D.27). Reported by <see cref="TaskDataSet.ValidateAsync"/>
    /// at each such grid, naming the first other element; <see cref="TaskDataSet.SetGridCells"/> refuses to store
    /// cells in such a file.
    /// </summary>
    /// <remarks>Arguments: {0} the file name, {1} the grid and its task, {2} the other element.</remarks>
    public static DiagnosticDescriptor GridFileShared { get; } = BuiltIn(
        "ISOX3007",
        "Grid file named by another element",
        "The grid file '{0}' of {1} is also named by {2}; each grid has a file of its own",
        DiagnosticSeverity.Error,
        DiagnosticCategory.Semantic);

    /// <summary>
    /// ISOX5001: an XML file is not encoded as UTF-8. Secondary sources say the standard requires UTF-8; the schemas do
    /// not say. It is read with the encoding it declares (or with <see cref="LoadOptions.Encoding"/>) and written as
    /// UTF-8.
    /// </summary>
    /// <remarks>Arguments: {0} the name of the encoding.</remarks>
    public static DiagnosticDescriptor NonUtf8Encoding { get; } = BuiltIn(
        "ISOX5001",
        "Not encoded as UTF-8",
        "The file is encoded as {0}, not UTF-8; it is read as {0} and will be written as UTF-8",
        DiagnosticSeverity.Info,
        DiagnosticCategory.Files,
        loadOnly: true);

    /// <summary>ISOX5002: the source contains more than one <c>TASKDATA.XML</c>; the one closest to the root is used.</summary>
    /// <remarks>Arguments: {0} the number of files, {1} the path of the one used.</remarks>
    public static DiagnosticDescriptor MultipleTaskDataFiles { get; } = BuiltIn(
        "ISOX5002",
        "More than one TASKDATA.XML",
        "{0} files are named TASKDATA.XML; '{1}' is used",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.Files,
        loadOnly: true);

    /// <summary>
    /// ISOX5003: a folder next to <c>TASKDATA.XML</c>. The schemas name files by bare names without a folder, so the
    /// files the task data names lie next to <c>TASKDATA.XML</c>; subfolders are not part of the set and are not saved
    /// with it.
    /// </summary>
    /// <remarks>Arguments: {0} the folder's path.</remarks>
    public static DiagnosticDescriptor SubfolderNotPartOfSet { get; } = BuiltIn(
        "ISOX5003",
        "Subfolder is not part of the set",
        "The folder '{0}' next to TASKDATA.XML is not part of the set and is not saved with it",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.Files,
        loadOnly: true);

    /// <summary>
    /// ISOX5004: a file of the set cannot be used, e.g. because it exceeds a size limit or is damaged.
    /// It is left out when the set is saved, except over the set's own source, where it is kept unchanged
    /// (<see cref="UnavailableFileKept"/>). Give it new content or remove it with <see cref="TaskDataSet.Files"/> to
    /// resolve this. Reported when loading, on every save and by <see cref="TaskDataSet.ValidateAsync"/>; for a TimeLog
    /// header also by <see cref="TaskDataSet.ReadTimeLogHeadersAsync"/>.
    /// </summary>
    /// <remarks>Arguments: {0} the file's path, {1} why, as text (<see cref="TaskDataSetFile.UnavailableReason"/>).</remarks>
    public static DiagnosticDescriptor FileUnavailable { get; } = BuiltIn(
        "ISOX5004",
        "File not available",
        "The file '{0}' is not available and is left out of the set: {1}",
        DiagnosticSeverity.Error,
        DiagnosticCategory.Files);

    /// <summary>
    /// ISOX5005: two files next to <c>TASKDATA.XML</c> have names that differ only in case. File names in task
    /// data are matched ignoring case, so only the first is part of the set.
    /// </summary>
    /// <remarks>Arguments: {0} the file's path, {1} the path of the file that is part of the set.</remarks>
    public static DiagnosticDescriptor FileNamesDifferOnlyInCase { get; } = BuiltIn(
        "ISOX5005",
        "File names differ only in case",
        "The file '{0}' differs from '{1}' only in case; only '{1}' is part of the set",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.Files,
        loadOnly: true);

    /// <summary>
    /// ISOX5006: an XML file that states no encoding or claims UTF-8 is not valid UTF-8. The encoding is not
    /// guessed: each invalid place is replaced by U+FFFD, which a save writes permanently, so every save of the
    /// set reports this again. Set <see cref="LoadOptions.Encoding"/> if the file's real encoding is known.
    /// </summary>
    /// <remarks>Arguments: {0} the file's path, {1} the number of places, {2} the byte offset of the first.</remarks>
    public static DiagnosticDescriptor InvalidUtf8 { get; } = BuiltIn(
        "ISOX5006",
        "Not valid UTF-8",
        "The file '{0}' is not valid UTF-8 in {1} place(s), the first at byte {2}; each was replaced by U+FFFD, "
            + "which saving writes permanently. If the file's encoding is known, load it with LoadOptions.Encoding set to it",
        DiagnosticSeverity.Error,
        DiagnosticCategory.Files);

    /// <summary>
    /// ISOX5007: a file read with <see cref="LoadOptions.Encoding"/> also contains valid multi-byte UTF-8
    /// sequences, which text in an 8-bit encoding practically never does. It is most likely damaged UTF-8, and
    /// its accented letters may now be garbled.
    /// </summary>
    /// <remarks>Arguments: {0} the file's path, {1} the byte offset of the first invalid byte, {2} the name of the encoding used.</remarks>
    public static DiagnosticDescriptor DamagedUtf8ReadWithEncoding { get; } = BuiltIn(
        "ISOX5007",
        "Damaged UTF-8 read with the given encoding",
        "The file '{0}' looks like damaged UTF-8 (first invalid byte at {1}), but is read as {2} as LoadOptions.Encoding specifies",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.Files,
        loadOnly: true);

    /// <summary>
    /// ISOX5008: a single XML file (usually <c>TASKDATA.XML</c>) was loaded by its path and files lie next to it that
    /// it does not reference. They are not part of the set (only the files it references are: those of its TimeLogs,
    /// grids, binary point files and attached files, the link list among them, and its external files), so saving the
    /// set elsewhere leaves them behind. Load the folder to include them.
    /// </summary>
    /// <remarks>Arguments: {0} the number of files, {1} the path of the XML file.</remarks>
    public static DiagnosticDescriptor FilesNextToSingleTaskData { get; } = BuiltIn(
        "ISOX5008",
        "Files next to a single TASKDATA.XML are not part of the set",
        "{0} file(s) next to '{1}' are not referenced by it, so they are not part of the set and are not saved with it elsewhere; load the folder to include them",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.Files,
        loadOnly: true);

    /// <summary>
    /// ISOX5010: the set is saved as a single XML file, but it has other files, e.g. binary log data or the link list.
    /// They are not written, so the saved set is incomplete. Save as a folder or zip file to keep them.
    /// </summary>
    /// <remarks>Arguments: {0} the number of files.</remarks>
    public static DiagnosticDescriptor FilesNotSavedWithXml { get; } = BuiltIn(
        "ISOX5010",
        "Files not saved with a single XML file",
        "{0} file(s) of the set are not saved, because only the XML file is written; save as a folder or zip file to keep them",
        DiagnosticSeverity.Error,
        DiagnosticCategory.Files);

    /// <summary>
    /// ISOX5011: a file that is not available to the set (see <see cref="FileUnavailable"/>) is kept unchanged, because
    /// the set is saved over the folder or zip file it was loaded from. Nothing is lost, but the file is still not part
    /// of the set. Remove it with <see cref="TaskDataSetFiles.Remove"/> to delete it there.
    /// </summary>
    /// <remarks>Arguments: {0} the file's path, {1} why, as text (<see cref="TaskDataSetFile.UnavailableReason"/>).</remarks>
    public static DiagnosticDescriptor UnavailableFileKept { get; } = BuiltIn(
        "ISOX5011",
        "Unavailable file kept unchanged",
        "The file '{0}' is not available to the set ({1}); it is kept unchanged where the set is saved",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.Files);

    /// <summary>
    /// ISOX5012: a file in the folder the set was saved to could not be removed: a file of the previous set there that
    /// the new set does not contain, or a file removed from the set with <see cref="TaskDataSetFiles.Remove"/>. The set
    /// is saved; the leftover file will be read as part of it when the folder is loaded, so remove it.
    /// </summary>
    /// <remarks>Arguments: {0} the file's name, {1} why, as the system gives it.</remarks>
    public static DiagnosticDescriptor LeftoverFileNotRemoved { get; } = BuiltIn(
        "ISOX5012",
        "Leftover file not removed",
        "The file '{0}' could not be removed from the folder ({1}); it will be read as part of the set when the folder is loaded",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.Files);

    /// <summary>
    /// ISOX5013: an element references a file that the set does not contain, e.g. a TimeLog whose <c>.BIN</c> file is
    /// missing. Reported when loading, on every save and by <see cref="TaskDataSet.ValidateAsync"/>, since the saved set is
    /// incomplete; for a TimeLog header also by <see cref="TaskDataSet.ReadTimeLogHeadersAsync"/>. Add the file with
    /// <see cref="TaskDataSetFiles.Set(string, byte[])"/>, or remove the element.
    /// </summary>
    /// <remarks>Arguments: {0} the element (code and ID), {1} the file name, {2} what to do (<see cref="MissingFileRemedy"/>), {3} why the name cannot be used, as text, or <see langword="null"/>.</remarks>
    public static DiagnosticDescriptor ReferencedFileMissing { get; } = BuiltIn(
        "ISOX5013",
        "Referenced file missing",
        "{0} references the file '{1}', which the set does not contain; {2}",
        DiagnosticSeverity.Error,
        DiagnosticCategory.Files);

    /// <summary>
    /// ISOX5014: an element states a file length that differs from the length of the file, which may be damaged or
    /// replaced. Reported when loading and by <see cref="TaskDataSet.ValidateAsync"/>. Saving sets the stated length to the
    /// actual one, unless it is longer than an attribute can state.
    /// </summary>
    /// <remarks>Arguments: {0} the element (code and ID), {1} the length it states, {2} the file's path, {3} the file's length.</remarks>
    public static DiagnosticDescriptor FileLengthMismatch { get; } = BuiltIn(
        "ISOX5014",
        "Stated file length differs",
        "{0} states a length of {1} bytes for '{2}', but the file has {3} bytes; saving states the actual length, if it is at most 4294967294 bytes",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.Files);

    /// <summary>
    /// ISOX5015: <c>TASKDATA.XML</c> references an external file (<c>XFR</c>) that the set does not contain, so the
    /// elements it holds are missing. Reported when loading, on every save and by <see cref="TaskDataSet.ValidateAsync"/>.
    /// The reference is kept, except where the set is merged into <c>TASKDATA.XML</c>
    /// (<see cref="ExternalFilesMode.Merge"/>, or a single XML file). Remove the reference with
    /// <see cref="TaskDataSet.RemoveExternalFile"/>.
    /// </summary>
    /// <remarks>Arguments: {0} the file name, {1} what happens to the reference (<see cref="FileOutcome"/>).</remarks>
    public static DiagnosticDescriptor ExternalFileMissing { get; } = BuiltIn(
        "ISOX5015",
        "External file missing",
        "XFR references the external file '{0}', which the set does not contain; the elements it holds are missing, and the reference is {1}",
        DiagnosticSeverity.Error,
        DiagnosticCategory.Files);

    /// <summary>
    /// ISOX5016: an external file cannot be read, e.g. because it is not well-formed XML or exceeds
    /// <see cref="LoadOptions.MaxXmlFileSize"/>, so its elements are not part of the model. Reported when loading, on
    /// every save and by <see cref="TaskDataSet.ValidateAsync"/>. Saving back to where the set was loaded from keeps the
    /// file and its reference unchanged; saving elsewhere copies the file unchanged if it can still be read as bytes; a
    /// save that merges the set into <c>TASKDATA.XML</c> leaves out the file and its reference. Remove it with
    /// <see cref="TaskDataSet.RemoveExternalFile"/>.
    /// </summary>
    /// <remarks>Arguments: {0} the file name, {1} why, as the system or the reader gives it, {2} what happens to the file (<see cref="FileOutcome"/>); a reference to a file left out of a save is left out too.</remarks>
    public static DiagnosticDescriptor ExternalFileUnreadable { get; } = BuiltIn(
        "ISOX5016",
        "External file unreadable",
        "The external file '{0}' cannot be read ({1}); its elements are missing, and it is {2}",
        DiagnosticSeverity.Error,
        DiagnosticCategory.Files);

    /// <summary>
    /// ISOX5018: an external file reference (<c>XFR</c>) gives a name that is not an external file name (a type code
    /// such as <c>TSK</c> and five digits), and the reference is kept as it is. A file named for an element that only
    /// <c>TASKDATA.XML</c> may hold (<c>AFE00000</c>, <c>TCC00000</c>), as real sets have them, is read all the same;
    /// <see cref="TaskDataSet.RemoveExternalFile"/> then places its elements in <c>TASKDATA.XML</c> and removes the
    /// reference. For any other name no file is read, and the reference cannot be changed or removed; only a merging or
    /// single-XML save leaves it out. Reported where it is read, and on every save that writes the reference and by
    /// <see cref="TaskDataSet.ValidateAsync"/>; a strict save (<see cref="SaveOptions.Strict"/>) refuses it.
    /// </summary>
    /// <remarks>Arguments: {0} the name as written.</remarks>
    public static DiagnosticDescriptor InvalidExternalFileName { get; } = BuiltIn(
        "ISOX5018",
        "Invalid external file name",
        "XFR names the external file '{0}', which is not a valid external file name; the reference is kept as it is",
        DiagnosticSeverity.Error,
        DiagnosticCategory.Files);

    /// <summary>
    /// ISOX5017: <c>TASKDATA.XML</c> references the same external file more than once; it is read once, and each
    /// reference is kept. Reported where it is read, and on every save that writes the references and by
    /// <see cref="TaskDataSet.ValidateAsync"/>.
    /// </summary>
    /// <remarks>Arguments: {0} the file name.</remarks>
    public static DiagnosticDescriptor DuplicateExternalFileReference { get; } = BuiltIn(
        "ISOX5017",
        "External file referenced again",
        "XFR references the external file '{0}' again; it is read once",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.Files);

    /// <summary>
    /// ISOX5019: a TimeLog header gives something that does not describe its records, e.g. a fixed value for a DLV or
    /// a second PTN. It is ignored; the records are read without it. The schema allows two PTN elements without saying
    /// how a second one applies; as isoxml-go and ADAPT's ISOv4Plugin do, only the first is used. Reported by
    /// <see cref="TaskDataSet.OpenTimeLogAsync"/> and <see cref="TaskDataSet.ValidateAsync"/>.
    /// </summary>
    /// <remarks>Arguments: {0} the header file, {1} what is ignored, as text (an attribute or element with its value as written, the path of a further PTN, or the DLVs from the first a record cannot refer to), {2} why (<see cref="TimeLogHeaderIssue"/>), {3} the number of values a record can refer to, for <see cref="TimeLogHeaderIssue.BeyondMaximumValues"/>, else <see langword="null"/>.</remarks>
    public static DiagnosticDescriptor TimeLogHeaderValueIgnored { get; } = BuiltIn(
        "ISOX5019",
        "TimeLog header value ignored",
        "In the TimeLog header '{0}', {1} is ignored: {2}",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.Files);

    /// <summary>
    /// ISOX5020: a DLV of a TimeLog header has an attribute that is missing or not valid, e.g. a DDI that is not four
    /// hexadecimal digits. The DLV keeps its index, so the other values are read correctly; this value lacks the
    /// attribute. Reported by <see cref="TaskDataSet.OpenTimeLogAsync"/> and <see cref="TaskDataSet.ValidateAsync"/>.
    /// </summary>
    /// <remarks>Arguments: {0} the header file, {1} the index of the DLV, {2} the attribute, {3} the value as written.</remarks>
    public static DiagnosticDescriptor InvalidTimeLogValueDefinition { get; } = BuiltIn(
        "ISOX5020",
        "Invalid TimeLog value definition",
        "In the TimeLog header '{0}', DLV {1} has no valid {2} ('{3}'); its values are read without it",
        DiagnosticSeverity.Error,
        DiagnosticCategory.Files);

    /// <summary>
    /// ISOX5021: in a TimeLog's binary file, damaged bytes were skipped before records (see
    /// <see cref="TimeLogs.TimeLogIssue.SkippedBytes"/>). Reported once per reading, for all such records.
    /// </summary>
    /// <remarks>Arguments: {0} the TimeLog, {1} the number of records, {2} the number of bytes skipped, {3} the byte offset of the first record.</remarks>
    public static DiagnosticDescriptor TimeLogBytesSkipped { get; } = BuiltIn(
        "ISOX5021",
        "TimeLog bytes skipped",
        "In the TimeLog '{0}', records with damaged bytes skipped before them: {1}, skipped bytes: {2}; the first such record is at byte {3}",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.Files);

    /// <summary>
    /// ISOX5022: in a TimeLog's binary file, records have the same time as the record before them (see
    /// <see cref="TimeLogs.TimeLogIssue.SameTime"/>). Reported once per reading, for all such records.
    /// </summary>
    /// <remarks>Arguments: {0} the TimeLog, {1} the number of records, {2} the byte offset of the first.</remarks>
    public static DiagnosticDescriptor TimeLogSameTime { get; } = BuiltIn(
        "ISOX5022",
        "TimeLog records with the same time",
        "In the TimeLog '{0}', records with the same time as the record before them: {1}; the first is at byte {2}",
        DiagnosticSeverity.Info,
        DiagnosticCategory.Files);

    /// <summary>
    /// ISOX5023: in a TimeLog's binary file, records have an earlier time than the record before them, on the same day
    /// (see <see cref="TimeLogs.TimeLogIssue.EarlierTime"/>). Reported once per reading, for all such records.
    /// </summary>
    /// <remarks>Arguments: {0} the TimeLog, {1} the number of records, {2} the byte offset of the first.</remarks>
    public static DiagnosticDescriptor TimeLogEarlierTime { get; } = BuiltIn(
        "ISOX5023",
        "TimeLog records with an earlier time",
        "In the TimeLog '{0}', records with an earlier time than the record before them: {1}; the first is at byte {2}",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.Files);

    /// <summary>
    /// ISOX5024: a TimeLog's binary file ends inside a record (see <see cref="TimeLogs.TimeLogIssue.Truncated"/>).
    /// </summary>
    /// <remarks>Arguments: {0} the TimeLog, {1} the byte offset of the record.</remarks>
    public static DiagnosticDescriptor TimeLogTruncated { get; } = BuiltIn(
        "ISOX5024",
        "TimeLog truncated",
        "The TimeLog '{0}' ends inside the record at byte {1}; the record holds what could be read",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.Files);

    /// <summary>
    /// ISOX5025: in a TimeLog's binary file, records refer to values the header does not define (see
    /// <see cref="TimeLogs.TimeLogIssue.InvalidValueIndex"/>). Reported once per reading, for all such records.
    /// </summary>
    /// <remarks>Arguments: {0} the TimeLog, {1} the number of records, {2} the byte offset of the first.</remarks>
    public static DiagnosticDescriptor TimeLogInvalidValueIndex { get; } = BuiltIn(
        "ISOX5025",
        "TimeLog value index not in the header",
        "In the TimeLog '{0}', records that refer to a value the header does not define, losing their later values: {1}; the first is at byte {2}",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.Files);

    /// <summary>
    /// ISOX5026: the end of a TimeLog's binary file holds no readable record (see
    /// <see cref="TimeLogs.TimeLogReader.UnreadBytes"/>).
    /// </summary>
    /// <remarks>Arguments: {0} the TimeLog, {1} the number of bytes.</remarks>
    public static DiagnosticDescriptor TimeLogUnreadBytes { get; } = BuiltIn(
        "ISOX5026",
        "TimeLog end not read",
        "The TimeLog '{0}' ends with bytes that hold no readable record and were not read: {1}",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.Files);

    /// <summary>
    /// ISOX5027: a grid's binary file is longer than its rows × columns × cell size; the cells are read, the bytes
    /// after them are not. Reported by <see cref="TaskDataSet.ReadGridCellsAsync"/>.
    /// </summary>
    /// <remarks>Arguments: {0} the grid file, {1} its length in bytes, {2} the rows, {3} the columns, {4} the bytes of a cell, {5} the length they need, {6} the bytes not read.</remarks>
    public static DiagnosticDescriptor GridFileTooLong { get; } = BuiltIn(
        "ISOX5027",
        "Grid file too long",
        "The grid file '{0}' has {1} bytes; {2} rows × {3} columns of {4} bytes need {5}, and the {6} bytes after them are not read",
        DiagnosticSeverity.Error,
        DiagnosticCategory.Files);

    /// <summary>
    /// ISOX5028: a binary point file ends within a point; the whole points are read, the bytes after them are not.
    /// Reported by <see cref="TaskDataSet.ReadPointsAsync"/> and <see cref="TaskDataSet.ReadPointFileAsync"/>, and by
    /// <see cref="TaskDataSet.ValidateAsync"/> for every point file.
    /// </summary>
    /// <remarks>Arguments: {0} the point file, {1} its length in bytes, {2} the bytes of a point, {3} the bytes not read.</remarks>
    public static DiagnosticDescriptor PointFileTruncated { get; } = BuiltIn(
        "ISOX5028",
        "Point file ends within a point",
        "The point file '{0}' has {1} bytes, which is not a whole number of {2}-byte points; the {3} bytes after the last whole point are not read",
        DiagnosticSeverity.Error,
        DiagnosticCategory.Files);

    /// <summary>
    /// ISOX5029: points of a binary point file hold a value outside the schema's range, e.g. an undefined type or a
    /// colour of 255; the values are kept as read, and storing them again with
    /// <see cref="TaskDataSet.SetPointFile"/> is refused until they are corrected. Reported once per value by
    /// <see cref="TaskDataSet.ReadPointsAsync"/> and <see cref="TaskDataSet.ReadPointFileAsync"/>, and by
    /// <see cref="TaskDataSet.ValidateAsync"/> for every point file.
    /// </summary>
    /// <remarks>Arguments: {0} the point file, {1} the number of points, {2} the value (<see cref="Model.PointFileFields"/>), {3} the index of the first point, {4} and {5} the smallest and largest value allowed.</remarks>
    public static DiagnosticDescriptor PointFileValueOutOfRange { get; } = BuiltIn(
        "ISOX5029",
        "Point file value out of range",
        "In the point file '{0}', {1} points hold a value outside the schema's range (the {2} must be from {4} to {5}); the values are kept as read; the first is the point at index {3} of the points read",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.Files);

    /// <summary>
    /// ISOX5030: the link list (<c>LINKLIST.XML</c>) cannot be read, e.g. because it is not well-formed XML or exceeds
    /// <see cref="LoadOptions.MaxXmlFileSize"/>, so <see cref="TaskDataSet.LinkList"/> is <see langword="null"/>.
    /// Reported when loading, on every save and by <see cref="TaskDataSet.ValidateAsync"/>. Saving back to where the set was
    /// loaded from keeps the file unchanged, saving elsewhere copies it unchanged, and saving a single XML file leaves
    /// it out, until <see cref="TaskDataSet.LinkList"/> is set: to a new link list, which replaces it, or to
    /// <see langword="null"/>, which removes it.
    /// </summary>
    /// <remarks>Arguments: {0} the link list's path, {1} why, as the system or the reader gives it, {2} what happens to the file (<see cref="FileOutcome"/>).</remarks>
    public static DiagnosticDescriptor LinkListUnreadable { get; } = BuiltIn(
        "ISOX5030",
        "Link list unreadable",
        "The link list '{0}' cannot be read ({1}); TaskDataSet.LinkList is empty, and the file is {2}",
        DiagnosticSeverity.Error,
        DiagnosticCategory.Files);

    /// <summary>
    /// ISOX5031: a binary point file cannot be read from storage, e.g. because it was removed or locked after loading,
    /// access to it is denied, it is larger than <see cref="LoadOptions.MaxSetSize"/> allows, or its zip entry is
    /// damaged or does not match its stated size or checksum. Reported by
    /// <see cref="TaskDataSet.ValidateAsync"/>, which then does not check the points of the file and continues; reading
    /// the points throws instead. A file the set does not contain or cannot use is reported as
    /// <see cref="ReferencedFileMissing"/> or <see cref="FileUnavailable"/>.
    /// </summary>
    /// <remarks>Arguments: {0} the file's path in the set, {1} the reason, as the system gives it.</remarks>
    public static DiagnosticDescriptor PointFileNotRead { get; } = BuiltIn(
        "ISOX5031",
        "Point file not read",
        "The point file '{0}' cannot be read ({1}); its points are not checked",
        DiagnosticSeverity.Error,
        DiagnosticCategory.Files);

    /// <summary>
    /// ISOX5032: a TimeLog header cannot be read, or does not describe the records: it is not well-formed XML, nests
    /// elements more than 256 levels deep, has a root element other than TIM, or logs a position field whose size in a
    /// record is not known; or it cannot be read
    /// from storage, e.g. because it was removed or locked after loading, access to it is denied, it is larger than
    /// <see cref="LoadOptions.MaxSetSize"/> allows, or its zip entry is damaged or does not match its stated size or
    /// checksum.
    /// <see cref="TaskDataSet.OpenTimeLogAsync"/> throws for such a TimeLog. Reported by
    /// <see cref="TaskDataSet.ValidateAsync"/>, which reads the header of every binary TimeLog, and by
    /// <see cref="TaskDataSet.ReadTimeLogHeadersAsync"/>, which also reports it for a TimeLog of a type other than 1. A header the set does not contain or cannot use is reported as
    /// <see cref="ReferencedFileMissing"/> or <see cref="FileUnavailable"/>.
    /// </summary>
    /// <remarks>Arguments: {0} the file's path in the set, {1} the reason.</remarks>
    public static DiagnosticDescriptor TimeLogHeaderNotRead { get; } = BuiltIn(
        "ISOX5032",
        "TimeLog header not read",
        "The TimeLog header '{0}' cannot be read ({1}); its TimeLog cannot be opened",
        DiagnosticSeverity.Error,
        DiagnosticCategory.Files);

    /// <summary>
    /// ISOX5033: the set has a file named as a grid's, a TimeLog's or a binary point file's (<c>GRDnnnnn.BIN</c>,
    /// <c>TLGnnnnn.BIN</c>, <c>TLGnnnnn.XML</c> or <c>PNTnnnnn.BIN</c>) that no element of the task data names, e.g.
    /// one left when its grid, TimeLog or point was removed, or by a grid renamed between two stores of its cells. A
    /// save keeps it with the set although nothing uses it, and an element later given its name would reference it.
    /// Remove it with <see cref="TaskDataSetFiles.Remove"/>, or name it again. Other files, such as those an attached
    /// file (<c>AFE</c>) would name, are not reported, and none is while an external file is missing or cannot be
    /// read, as its elements may name them. Reported only by <see cref="TaskDataSet.ValidateAsync"/>, not
    /// when loading or saving.
    /// </summary>
    /// <remarks>Arguments: {0} the file's path in the set.</remarks>
    public static DiagnosticDescriptor FileNotNamed { get; } = BuiltIn(
        "ISOX5033",
        "File not named",
        "No element of the task data names the file '{0}'; a save keeps it with the set although nothing uses it",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.Files);

    /// <summary>
    /// ISOX5034: in a set of version 1 or 2, a TimeLog header gives values for the time and the position, which would
    /// then be the same for every record, but the first record shows that the records hold the time and every position
    /// field themselves. They are read from the records. The library does not support these versions and knows no schema of them; ADAPT's
    /// ISOv4Plugin reads such TimeLogs so too. Reported by <see cref="TaskDataSet.OpenTimeLogAsync"/> only, as it takes
    /// the binary file to tell.
    /// </summary>
    /// <remarks>Arguments: {0} the header file, {1} the major version of the set, as a number.</remarks>
    public static DiagnosticDescriptor TimeLogHeaderNotFollowed { get; } = BuiltIn(
        "ISOX5034",
        "TimeLog header not followed",
        "The TimeLog header '{0}' gives fixed values for the position, but the first record holds its own; the records are read with every position field. Version {1} is not supported",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.Files);

    /// <summary>
    /// ISOX6001: a field of a DDI export entry cannot be read; it is left empty. Reported by
    /// <see cref="DataDictionary.DdiDictionary.LoadIsobusNetExportAsync"/>.
    /// </summary>
    /// <remarks>Arguments: {0} the DDI, {1} the field as the export names it, {2} the text.</remarks>
    public static DiagnosticDescriptor DdiExportFieldUnreadable { get; } = BuiltIn(
        "ISOX6001",
        "DDI export field unreadable",
        "DD Entity {0}: the value '{2}' of the field '{1}' cannot be read; it is left empty",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.DataDictionary);

    /// <summary>
    /// ISOX6002: an entry of a DDI export has no readable DDI number; it is skipped. Reported by
    /// <see cref="DataDictionary.DdiDictionary.LoadIsobusNetExportAsync"/>.
    /// </summary>
    /// <remarks>Arguments: {0} the entry's first line.</remarks>
    public static DiagnosticDescriptor DdiExportEntryUnreadable { get; } = BuiltIn(
        "ISOX6002",
        "DDI export entry unreadable",
        "The entry '{0}' has no readable DDI number; it is skipped",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.DataDictionary);

    /// <summary>
    /// ISOX6003: a DDI appears more than once in a DDI export; the first entry is used. Reported by
    /// <see cref="DataDictionary.DdiDictionary.LoadIsobusNetExportAsync"/>.
    /// </summary>
    /// <remarks>Arguments: {0} the DDI.</remarks>
    public static DiagnosticDescriptor DdiExportDuplicateEntry { get; } = BuiltIn(
        "ISOX6003",
        "Duplicate DDI export entry",
        "DD Entity {0} appears more than once; the first entry is used",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.DataDictionary);

    /// <summary>
    /// ISOX6004: a field name of a DDI export entry is not where the export puts it; the fields from the one before
    /// it on are left empty, since their text cannot be told apart. Reported by
    /// <see cref="DataDictionary.DdiDictionary.LoadIsobusNetExportAsync"/>.
    /// </summary>
    /// <remarks>Arguments: {0} the DDI, {1} the field missing, {2} the first field left empty.</remarks>
    public static DiagnosticDescriptor DdiExportFieldMissing { get; } = BuiltIn(
        "ISOX6004",
        "DDI export field missing",
        "DD Entity {0}: the field '{1}' is missing; the fields from '{2}' on are left empty",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.DataDictionary);

    /// <summary>
    /// ISOX7001: converting to another version removes an element, an attribute or a file that the target version does
    /// not define, e.g. a guidance group with its point files for version 3. Reported by
    /// <see cref="TaskDataSet.ConvertAsync"/> once per kind, at the first element, with their number; with
    /// <see cref="ConversionOptions.Strict"/> the conversion is refused instead.
    /// </summary>
    /// <remarks>Arguments: {0} what is removed, as text (an element, attribute or file, with an ID, or a count when it is removed from several), {1} the target version.</remarks>
    public static DiagnosticDescriptor RemovedByConversion { get; } = BuiltIn(
        "ISOX7001",
        "Removed by conversion",
        "{0} is not defined in ISOXML version {1} and is removed",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.Conversion);

    /// <summary>
    /// ISOX7002: converting to another version changes a value that the target version defines only in part: the flags
    /// it does not define are cleared, e.g. the control source flag of device process data for version 3. Reported by
    /// <see cref="TaskDataSet.ConvertAsync"/> once per attribute and value, at the first element, with their number;
    /// with <see cref="ConversionOptions.Strict"/> the conversion is refused instead.
    /// </summary>
    /// <remarks>Arguments: {0} the attribute (with the element's ID, or a count), {1} the value, {2} the target version, {3} the value it becomes.</remarks>
    public static DiagnosticDescriptor ValueChangedByConversion { get; } = BuiltIn(
        "ISOX7002",
        "Value changed by conversion",
        "{0} is {1}, which ISOXML version {2} does not fully define; it becomes {3}",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.Conversion);

    /// <summary>
    /// ISOX7003: a value that the target version does not define, e.g. the task status Template for version 3. The
    /// conversion does not choose another value: it is refused, and nothing changes. Set a value the target version
    /// defines, or remove the element, and convert again. Reported by <see cref="TaskDataSet.ConvertAsync"/>.
    /// </summary>
    /// <remarks>Arguments: {0} the attribute and the element's ID, {1} the value, {2} the target version.</remarks>
    public static DiagnosticDescriptor ValueNotInTargetVersion { get; } = BuiltIn(
        "ISOX7003",
        "Value not defined in the target version",
        "{0} is {1}, which ISOXML version {2} does not define; set a value it defines, then convert",
        DiagnosticSeverity.Error,
        DiagnosticCategory.Conversion);

    /// <summary>
    /// ISOX7004: something that cannot be converted to the target version without an interpretation, e.g. an
    /// allocation stamp with two positions, a structure label longer than version 3 allows, a point file holding points
    /// of a type version 3 does not define, or an external file that cannot be read. The conversion is refused, and nothing changes. Reported by <see cref="TaskDataSet.ConvertAsync"/>.
    /// </summary>
    /// <remarks>Arguments: {0} what cannot be converted, as text, {1} the target version, {2} why (<see cref="ConversionRefusal"/>), {3} to {6} the values it names, <see langword="null"/> where it names fewer.</remarks>
    public static DiagnosticDescriptor CannotBeConverted { get; } = BuiltIn(
        "ISOX7004",
        "Cannot be converted",
        "{0} cannot be converted to ISOXML version {1}: {2}",
        DiagnosticSeverity.Error,
        DiagnosticCategory.Conversion);

    /// <summary>
    /// ISOX7005: converting to version 3, which has no binary point files, writes the points of point files into the
    /// task data and removes the files. Reported by <see cref="TaskDataSet.ConvertAsync"/> once, at the first point
    /// file, with the number of points of all point files.
    /// </summary>
    /// <remarks>Arguments: {0} the points and files, as text.</remarks>
    public static DiagnosticDescriptor PointFileInlined { get; } = BuiltIn(
        "ISOX7005",
        "Point file written inline",
        "{0} are written into the task data, as ISOXML version 3 has no point files",
        DiagnosticSeverity.Info,
        DiagnosticCategory.Conversion);

    /// <summary>
    /// ISOX7006: converting to version 4 rounds coordinates (of grids, points and positions) that were read with more
    /// than the 9 fraction digits version 4 allows; 10^-9 degrees is about 0.1 mm, so this is information, and
    /// <see cref="ConversionOptions.Strict"/> allows it. Reported by <see cref="TaskDataSet.ConvertAsync"/> once, at the
    /// task data file, with the number of coordinates in all files of the set.
    /// </summary>
    /// <remarks>Arguments: {0} the number of coordinates.</remarks>
    public static DiagnosticDescriptor CoordinatesRounded { get; } = BuiltIn(
        "ISOX7006",
        "Coordinates rounded",
        "{0} coordinates with more than 9 fraction digits are rounded to 9, as ISOXML version 4 allows",
        DiagnosticSeverity.Info,
        DiagnosticCategory.Conversion);

    /// <summary>
    /// ISOX7007: the set's version (<see cref="Model.IsoTaskData.VersionMajor"/>) is neither 3 nor 4, e.g. a value
    /// loaded from a file that the standard does not define (<see cref="UndefinedEnumValue"/>). The library knows the
    /// differences between versions 3 and 4 only, so it cannot tell what converting such a set changes; nothing changes.
    /// Reported by <see cref="TaskDataSet.ConvertAsync"/> at the root element.
    /// </summary>
    /// <remarks>Arguments: {0} the set's version as read, {1} the target version.</remarks>
    public static DiagnosticDescriptor SourceVersionNotSupported { get; } = BuiltIn(
        "ISOX7007",
        "Source version not supported",
        "The set is version {0} (ISO11783_TaskData.VersionMajor), not 3 or 4, so what converting it to version {1} changes is not known; nothing changed",
        DiagnosticSeverity.Error,
        DiagnosticCategory.Conversion);

    /// <summary>
    /// The URL of <c>docs/diagnostics.md</c> at the release tag of <paramref name="informationalVersion"/>, e.g.
    /// <c>v0.3.0</c> from <c>0.3.0+1af2ac1</c>; on the main branch for a prerelease or an unknown version.
    /// </summary>
    internal static string DocsUrlFor(string? informationalVersion)
    {
        // A prerelease, such as 0.3.0-alpha.0.2 between releases, has a '-'.
        var parts = informationalVersion?.Split('+')[0].Split('-');
        var reference = parts is [{ Length: > 0 } release] ? "v" + release : "main";
        return "https://github.com/FantasyTeddy/AgriSharp.IsoXml/blob/" + reference + "/docs/diagnostics.md";
    }

    private static DiagnosticDescriptor BuiltIn(
        string id, string title, string messageFormat, DiagnosticSeverity defaultSeverity, DiagnosticCategory category, bool loadOnly = false) =>
        new(id, title, messageFormat, defaultSeverity, category, new Uri(DocsUrl + "#" + id.ToLowerInvariant())) { IsLoadOnly = loadOnly };
}
