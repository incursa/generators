namespace Incursa.Generators;

using Incursa.Generators.Engine;
using Microsoft.CodeAnalysis;

/// <summary>Generates C# atomic value types from portable Generator v2 definitions.</summary>
[Generator(LanguageNames.CSharp)]
public sealed class AtomicValueSourceGenerator : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        new RoslynIncrementalGenerationAdapter<SemanticIrModel>(
            target => new DeterministicGenerationEngine<SemanticIrModel>(new SemanticIrFrontend(), new CSharpAtomicValueBackend(target)),
            new[] { ".atomic.json" }).Initialize(context);
    }
}
