using System;
using System.Globalization;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Diagnostics;

/// <summary>The English words for the enum values diagnostics carry as arguments.</summary>
internal static class DiagnosticPhrases
{
    /// <summary>
    /// The arguments with each enum value that has words replaced by them, formatted with the arguments, so that a
    /// message reads as text; other values are kept.
    /// </summary>
    public static object?[] InWords(object?[] args)
    {
        object?[]? words = null;
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] is Enum value && Phrase(value) is { } phrase)
            {
                words ??= (object?[])args.Clone();
                words[i] = string.Format(CultureInfo.InvariantCulture, phrase, args);
            }
        }

        return words ?? args;
    }

    private static string? Phrase(Enum value) => value switch
    {
        FileOutcome.Kept => "kept",
        FileOutcome.KeptUnchanged => "kept unchanged",
        FileOutcome.SavedUnchanged => "saved unchanged",
        FileOutcome.LeftOut => "left out of this save",
        FileOutcome.LeftOutUnreadable => "left out of this save with its reference, as it could not be read at all",
        GridZoneProblem.NoTreatmentZones => "its task has no treatment zones",
        GridZoneProblem.NoZoneCode => "it names no treatment zone",
        GridZoneProblem.ZoneMissing => "its task has no treatment zone {3}",
        GridZoneProblem.ZoneWithoutVariables => "its treatment zone {3} has no process data variables",
        ConversionRefusal.LabelLength => "{3} has {4} bytes; version 3 allows exactly {5}",
        ConversionRefusal.EmptyValue => "{3} is empty, which version {4} allows only for a value held in a binary point file",
        ConversionRefusal.ChildCountBelowMinimum => "it has {3} {4} elements; version {1} allows at least {5}",
        ConversionRefusal.ChildCountNotExact => "it has {3} {4} elements; version {1} allows exactly {5}",
        ConversionRefusal.ChildCountOutOfRange => "it has {3} {4} elements; version {1} allows {5} to {6}",
        ConversionRefusal.ExternalFileUnreadable => "it cannot be read, so its elements cannot be converted",
        ConversionRefusal.PointFileUnreadable => "{3}",
        ConversionRefusal.PointTypesNotInTarget =>
            "its point file '{3}' holds points of type {4}, which version {1} does not define; replace it with points of a type it defines, or remove it",
        ConversionRefusal.PointWithoutType => "it has no type, which version 3 requires",
        TimeLogHeaderIssue.TimeStated => "every record holds its own time",
        TimeLogHeaderIssue.SecondPosition => "only the first PTN is used, as in other implementations",
        TimeLogHeaderIssue.UnknownPositionField => "the standard defines no such position field",
        TimeLogHeaderIssue.InvalidPositionValue => "it is not a valid value",
        TimeLogHeaderIssue.FixedValue => "the records hold the values",
        TimeLogHeaderIssue.BeyondMaximumValues => "they are never used, as a record can refer to the first {3} values only",
        ChildCountLimit.AtLeast => "at least {5}",
        ChildCountLimit.AtMost => "at most {5}",
        MissingFileRemedy.AddOrRemove => "add the file with TaskDataSet.Files.Set, or remove the {0}",
        MissingFileRemedy.InvalidName => "'{1}' cannot be the name of a file of the set: {3}",
        PointFileFields.Type => "type",
        PointFileFields.Latitude => "latitude",
        PointFileFields.Longitude => "longitude",
        PointFileFields.Height => "height",
        PointFileFields.Colour => "colour",
        PointFileFields.HorizontalAccuracy => "horizontal accuracy",
        PointFileFields.VerticalAccuracy => "vertical accuracy",
        _ => null,
    };
}
