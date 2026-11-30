namespace Incursa.Generators;

using Incursa.Generators.Engine;
using Microsoft.CodeAnalysis;

/// <summary>Generates C# catalog value types from portable Generator v2 definitions.</summary>
[Generator(LanguageNames.CSharp)]
public sealed class CatalogValueSourceGenerator : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var engine = new DeterministicGenerationEngine<SemanticIrModel>(
            new SemanticIrFrontend(),
            new CSharpCatalogValueBackend());
        new RoslynIncrementalGenerationAdapter<SemanticIrModel>(engine, new[] { ".catalog.json" }).Initialize(context);
    }
}
