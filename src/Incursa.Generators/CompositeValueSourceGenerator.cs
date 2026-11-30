namespace Incursa.Generators;

using Incursa.Generators.Engine;
using Microsoft.CodeAnalysis;

/// <summary>Generates C# composite value types from portable Generator v2 definitions.</summary>
[Generator(LanguageNames.CSharp)]
public sealed class CompositeValueSourceGenerator : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        // Atomic definitions participate so generated atomic part references resolve against the same IR.
        new RoslynIncrementalGenerationAdapter<SemanticIrModel>(
            target => new DeterministicGenerationEngine<SemanticIrModel>(new SemanticIrFrontend(), new CSharpCompositeValueBackend(target)),
            new[] { ".atomic.json", ".composite.json" }).Initialize(context);
    }
}
