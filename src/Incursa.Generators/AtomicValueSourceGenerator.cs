namespace Incursa.Generators;

using Incursa.Generators.Engine;
using Microsoft.CodeAnalysis;

/// <summary>Generates C# atomic value types from portable Generator v2 definitions.</summary>
[Generator(LanguageNames.CSharp)]
public sealed class AtomicValueSourceGenerator : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var engine = new DeterministicGenerationEngine<SemanticIrModel>(
            new SemanticIrFrontend(),
            new CSharpAtomicValueBackend());
        new RoslynIncrementalGenerationAdapter<SemanticIrModel>(engine, new[] { ".atomic.json" }).Initialize(context);
    }
}
