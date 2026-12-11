using System.Linq;
using Microsoft.CodeAnalysis;

namespace AgriSharp.IsoXml.Generators;

/// <summary>
/// Generates the XML serializer for the hand-written ISOXML model: property implementations,
/// attribute reading and writing, child handling, reference visiting and cloning, the structural
/// checks and the version conversion, plus one converter per enumeration. The output is
/// reflection-free and AOT-friendly.
/// </summary>
[Generator(LanguageNames.CSharp)]
public sealed class SerializerGenerator : IIncrementalGenerator
{
    /// <inheritdoc/>
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var elements = context.SyntaxProvider.ForAttributeWithMetadataName(
            ModelParser.ElementAttribute,
            predicate: static (node, _) => node is Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax,
            transform: ModelParser.Parse);

        context.RegisterSourceOutput(elements, static (spc, element) =>
        {
            foreach (var diagnostic in element.Diagnostics)
            {
                spc.ReportDiagnostic(diagnostic.ToDiagnostic());
            }

            if (element.Diagnostics.Count == 0)
            {
                spc.AddSource(element.Namespace + "." + element.ClassName + ".g.cs", ElementEmitter.Emit(element));
            }
        });

        var enums = elements
            .SelectMany(static (element, _) => element.Enums)
            .Collect();

        context.RegisterSourceOutput(enums, static (spc, all) =>
        {
            foreach (var model in all.GroupBy(e => e.FullName).Select(g => g.First()))
            {
                spc.AddSource(ModelParser.Namespace + "." + model.Name + "Converter.g.cs", EnumEmitter.Emit(model));
            }
        });
    }
}
