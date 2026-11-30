namespace Incursa.Generators.Tests;

using Incursa.Generators.Engine;
using Incursa.Generators.TypeScript;
using Shouldly;

public sealed class GeneratorV2DocumentationExamplesTests
{
    private static readonly string[] DocumentedExamples =
    [
        "CurrencyLike.catalog.json",
        "PositiveLength.atomic.json",
        "QualifiedCode.composite.json",
    ];

    [Fact]
    public void Documented_portable_examples_generate_deterministically_for_both_reference_backends()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "SchemaV2", "Examples");
        var inputs = DocumentedExamples
            .Select(fileName => new DefinitionInput(fileName, File.ReadAllText(Path.Combine(root, fileName))))
            .ToArray();
        var request = new GenerationRequest(new DefinitionBatch(inputs));

        AssertBackend(new CSharpPortableBackend(), request, expectedArtifacts: 3);
        AssertBackend(new TypeScriptJavaScriptBackend(), request, expectedArtifacts: 6);
    }

    private static void AssertBackend(
        IGenerationBackend<SemanticIrModel> backend,
        GenerationRequest request,
        int expectedArtifacts)
    {
        var engine = new DeterministicGenerationEngine<SemanticIrModel>(new SemanticIrFrontend(), backend);
        var first = engine.Generate(request, TestContext.Current.CancellationToken);
        var repeated = engine.Generate(request, TestContext.Current.CancellationToken);

        first.Success.ShouldBeTrue(Format(first.Diagnostics));
        first.Diagnostics.ShouldBeEmpty();
        first.Artifacts.Count.ShouldBe(expectedArtifacts);
        first.Definitions.Select(static definition => definition.Family).ShouldBe(["catalog", "atomic", "composite"], ignoreOrder: true);
        first.OutputHash.ShouldBe(repeated.OutputHash);
        first.Artifacts.Select(static artifact => (artifact.RelativePath, artifact.ContentHash)).ShouldBe(
            repeated.Artifacts.Select(static artifact => (artifact.RelativePath, artifact.ContentHash)));
    }

    private static string Format(IEnumerable<GenerationDiagnostic> diagnostics) =>
        string.Join(Environment.NewLine, diagnostics.Select(static item => $"{item.Id}: {item.Message}"));
}
