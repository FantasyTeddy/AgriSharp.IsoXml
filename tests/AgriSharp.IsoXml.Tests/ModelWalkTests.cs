using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Tests;

/// <summary>
/// The set walks the model by hand to find the elements that reference files. These tests fill every place the model
/// allows an element, so that a new place for such an element fails here rather than going unnoticed.
/// </summary>
public sealed class ModelWalkTests
{
    [Fact]
    public async Task Every_element_that_references_a_file_is_found_wherever_the_model_allows_it()
    {
        var set = new TaskDataSet(IsoVersion.V4, IsoDataTransferOrigin.Fmis);
        Fill(set.TaskData, []);
        var number = 0;
        var expected = set.TaskData.GetDescendantElements().OfType<IStatesFileLength>().Cast<IsoElement>().ToList();
        foreach (var element in expected)
        {
            number++;
            switch (element)
            {
                case IsoAttachedFile attached:
                    attached.FileNameWithExtension = $"FILE{number:D4}.PDF";
                    break;
                case IsoTimeLog timeLog:
                    timeLog.FileName = $"TLG{number:D5}";
                    break;
                case IsoGrid grid:
                    grid.FileName = $"GRD{number:D5}";
                    break;
                case IsoPoint point:
                    point.FileName = $"PNT{number:D5}";
                    break;
                default:
                    throw new InvalidOperationException($"Give {element.GetType().Name} a file name here.");
            }
        }

        var result = await set.ValidateAsync(cancellationToken: TestContext.Current.CancellationToken);

        // A TimeLog references its header and its binary file.
        var references = expected.SelectMany(e => e is IsoTimeLog ? new[] { e, e } : [e]);
        var reported = result.Diagnostics.Where(d => d.Descriptor == IsoXmlDiagnostics.ReferencedFileMissing).Select(d => d.Element);
        Assert.Equal(references.Select(Describe).OrderBy(s => s, StringComparer.Ordinal), reported.Select(Describe).OrderBy(s => s, StringComparer.Ordinal));
        Assert.Contains(expected, e => e is IsoPoint);
    }

    /// <summary>Adds one element of each child kind, recursively, without repeating a type on its own path.</summary>
    private static void Fill(IsoElement element, HashSet<Type> path)
    {
        path.Add(element.GetType());
        foreach (var property in element.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.PropertyType is not { IsGenericType: true } list || list.GetGenericTypeDefinition() != typeof(IsoList<>))
            {
                continue;
            }

            var childType = list.GetGenericArguments()[0];
            if (path.Contains(childType))
            {
                continue;
            }

            var child = (IsoElement)Activator.CreateInstance(childType)!;
            list.GetMethod("Add")!.Invoke(property.GetValue(element), [child]);
            Fill(child, path);
        }

        path.Remove(element.GetType());
    }

    /// <summary>The element's path of codes, e.g. <c>PFD/GGP/GPN/PLN/LSG/PNT</c>.</summary>
    private static string Describe(IsoElement? element)
    {
        var codes = new List<string>();
        for (var e = element; e is not null and not IsoTaskData; e = e.Parent)
        {
            codes.Insert(0, e.ElementCode);
        }

        return string.Join("/", codes);
    }
}
