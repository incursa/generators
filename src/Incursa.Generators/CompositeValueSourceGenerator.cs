namespace Incursa.Generators;

using Incursa.Generators.Engine;
using Microsoft.CodeAnalysis;

/// <summary>Generates C# composite value types from portable Generator v2 definitions.</summary>
[Generator(LanguageNames.CSharp)]
public sealed class CompositeValueSourceGenerator : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var engine = new DeterministicGenerationEngine<SemanticIrModel>(
            new SemanticIrFrontend(),
            new CSharpCompositeValueBackend());
        // Atomic definitions participate so generated atomic part references resolve against the same IR.
        new RoslynIncrementalGenerationAdapter<SemanticIrModel>(engine, new[] { ".atomic.json", ".composite.json" }).Initialize(context);
    }
}
