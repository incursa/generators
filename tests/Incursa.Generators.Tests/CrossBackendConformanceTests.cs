namespace Incursa.Generators.Tests;

using System.Text.Json;
using Incursa.Generators.Engine;
using Incursa.Generators.TypeScript;
using Shouldly;

public sealed class CrossBackendConformanceTests
{
    [Fact]
    public void Shared_semantic_model_and_manifests_are_backend_neutral_and_deterministic()
    {
        var request = new GenerationRequest(new DefinitionBatch(ReadDefinitions()));
        var csharp = Generate(new CSharpPortableBackend(), request);
        var csharpRepeated = Generate(new CSharpPortableBackend(), request);
        var typescript = Generate(new TypeScriptJavaScriptBackend(), request);
        var typescriptRepeated = Generate(new TypeScriptJavaScriptBackend(), request);

        csharp.Success.ShouldBeTrue(Format(csharp.Diagnostics));
        typescript.Success.ShouldBeTrue(Format(typescript.Diagnostics));
        csharp.InputHash.ShouldBe(typescript.InputHash);
        csharp.SemanticHash.ShouldBe(typescript.SemanticHash);
        csharp.Definitions.Select(static item => (item.Id, item.Family, item.SemanticHash)).ShouldBe(
            typescript.Definitions.Select(static item => (item.Id, item.Family, item.SemanticHash)));
        csharp.Artifacts.Count.ShouldBe(9);
        typescript.Artifacts.Count.ShouldBe(18);
        csharp.Artifacts.Single(static item => item.RelativePath.EndsWith("PortableCode.catalog.g.cs", StringComparison.Ordinal)).Content.ShouldContain("IReadOnlyList<SourceReference> Sources");
        typescript.Artifacts.Single(static item => item.RelativePath.EndsWith("PortableCode.catalog.g.mjs", StringComparison.Ordinal)).Content.ShouldContain("sourceId: \"example.catalog\"");

        AssertDeterministic(csharp, csharpRepeated);
        AssertDeterministic(typescript, typescriptRepeated);

        var csharpManifest = GenerationManifest.FromResult(csharp);
        var typescriptManifest = GenerationManifest.FromResult(typescript);
        csharpManifest.InputHash.ShouldBe(typescriptManifest.InputHash);
        csharpManifest.SemanticHash.ShouldBe(typescriptManifest.SemanticHash);
        csharpManifest.Definitions.ShouldBe(typescriptManifest.Definitions);
        csharpManifest.BackendId.ShouldNotBe(typescriptManifest.BackendId);
        csharpManifest.OutputHash.ShouldNotBe(typescriptManifest.OutputHash);
    }

    [Fact]
    public void Structural_dimensions_do_not_erase_semantic_kinds_or_authorize_incompatible_operations()
    {
        var semanticRequest = RequestFrom("Semantic");
        var diagnostics = new List<GenerationDiagnostic>();
        var document = new SemanticIrFrontend().ParseAndValidate(semanticRequest.Definitions, diagnostics, TestContext.Current.CancellationToken);
        diagnostics.ShouldBeEmpty();
        var model = document.ShouldNotBeNull().Value;
        var absolute = model.Definitions.Single(static item => string.Equals(item.Id, "Conformance.TemperatureAbsolute", StringComparison.Ordinal)).Quantity.ShouldNotBeNull();
        var interval = model.Definitions.Single(static item => string.Equals(item.Id, "Conformance.TemperatureInterval", StringComparison.Ordinal)).Quantity.ShouldNotBeNull();
        absolute.Dimension.ShouldBe(interval.Dimension);
        absolute.Kind.ShouldNotBe(interval.Kind);

        var csharp = Generate(new CSharpPortableBackend(), semanticRequest);
        var typescript = Generate(new TypeScriptJavaScriptBackend(), semanticRequest);
        csharp.Success.ShouldBeTrue(Format(csharp.Diagnostics));
        typescript.Success.ShouldBeTrue(Format(typescript.Diagnostics));
        csharp.SemanticHash.ShouldBe(typescript.SemanticHash);
        typescript.Artifacts.Single(static item => item.RelativePath.EndsWith("TemperatureAbsolute.atomic.g.mjs", StringComparison.Ordinal)).Content.ShouldContain("kind: \"temperature.absolute\"");
        typescript.Artifacts.Single(static item => item.RelativePath.EndsWith("TemperatureInterval.atomic.g.mjs", StringComparison.Ordinal)).Content.ShouldContain("kind: \"temperature.interval\"");

        var incompatibleRequest = RequestFrom("Incompatible");
        var incompatibleCSharp = Generate(new CSharpPortableBackend(), incompatibleRequest);
        var incompatibleTypeScript = Generate(new TypeScriptJavaScriptBackend(), incompatibleRequest);
        incompatibleCSharp.Success.ShouldBeFalse();
        incompatibleTypeScript.Success.ShouldBeFalse();
        incompatibleCSharp.Artifacts.ShouldBeEmpty();
        incompatibleTypeScript.Artifacts.ShouldBeEmpty();
        Normalize(incompatibleCSharp.Diagnostics).ShouldBe(Normalize(incompatibleTypeScript.Diagnostics));
        incompatibleCSharp.Diagnostics.Any(static item => string.Equals(item.Id, "GENV2325", StringComparison.Ordinal) && string.Equals(item.Location?.Pointer, "/transforms/0", StringComparison.Ordinal)).ShouldBeTrue();
    }

    [Fact]
    public void Invalid_fixture_diagnostics_are_the_same_before_backend_lowering()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "CrossBackendConformance", "Invalid");
        using var expectedDocument = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "expected-diagnostics.json")));
        foreach (var fixture in expectedDocument.RootElement.EnumerateObject())
        {
            var input = new DefinitionInput(fixture.Name, File.ReadAllText(Path.Combine(root, fixture.Name)));
            var request = new GenerationRequest(new DefinitionBatch([input]));
            var csharp = Generate(new CSharpPortableBackend(), request);
            var typescript = Generate(new TypeScriptJavaScriptBackend(), request);

            csharp.Success.ShouldBeFalse();
            typescript.Success.ShouldBeFalse();
            csharp.Artifacts.ShouldBeEmpty();
            typescript.Artifacts.ShouldBeEmpty();
            Normalize(csharp.Diagnostics).ShouldBe(Normalize(typescript.Diagnostics));

            var expected = fixture.Value.EnumerateArray()
                .Select(static item => (item.GetProperty("id").GetString()!, item.GetProperty("pointer").GetString()!))
                .ToArray();
            csharp.Diagnostics.Select(static item => (item.Id, item.Location?.Pointer ?? string.Empty)).ShouldBe(expected);
        }
    }

    [Fact]
    public void Unsupported_exact_transform_capabilities_are_diagnosed_not_reduced()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "ReferenceDataFixtures", "Readiness", "semantic");
        var request = new GenerationRequest(new DefinitionBatch(Directory.GetFiles(root, "*.json")
            .OrderBy(static path => path, StringComparer.Ordinal)
            .Select(static path => new DefinitionInput(Path.GetFileName(path), File.ReadAllText(path)))
            .ToArray()));

        var csharp = Generate(new CSharpPortableBackend(), request);
        var typescript = Generate(new TypeScriptJavaScriptBackend(), request);

        csharp.Success.ShouldBeFalse();
        csharp.Artifacts.ShouldBeEmpty();
        csharp.Diagnostics.Any(static item => item.Id is "GENV2403" or "GENV2406").ShouldBeTrue();
        typescript.Success.ShouldBeTrue(Format(typescript.Diagnostics));
        var scaled = typescript.Artifacts.Single(static item => item.RelativePath.EndsWith("Scaled.atomic.g.mjs", StringComparison.Ordinal));
        scaled.Content.ShouldContain("numerator: \"1\", denominator: \"100\"");
        scaled.Content.ShouldContain("coefficient: \"125\", scale: 3");
        scaled.Content.ShouldContain("kind: \"integer\", value: \"32\"");
        scaled.Content.ShouldNotContain("parseFloat");
    }

    private static GenerationResult Generate(IGenerationBackend<SemanticIrModel> backend, GenerationRequest request) =>
        new DeterministicGenerationEngine<SemanticIrModel>(new SemanticIrFrontend(), backend)
            .Generate(request, TestContext.Current.CancellationToken);

    private static void AssertDeterministic(GenerationResult first, GenerationResult second)
    {
        first.OutputHash.ShouldBe(second.OutputHash);
        first.Artifacts.Select(static item => (item.RelativePath, item.ContentHash)).ShouldBe(
            second.Artifacts.Select(static item => (item.RelativePath, item.ContentHash)));
        GenerationManifest.FromResult(first).Serialize().ShouldBe(GenerationManifest.FromResult(second).Serialize());
    }

    private static IReadOnlyList<DefinitionInput> ReadDefinitions() => Directory
        .GetFiles(Path.Combine(AppContext.BaseDirectory, "ReferenceDataFixtures", "Definitions"), "*.json")
        .OrderBy(static path => path, StringComparer.Ordinal)
        .Select(static path => new DefinitionInput(Path.GetFileName(path), File.ReadAllText(path)))
        .ToArray();

    private static GenerationRequest RequestFrom(string directory)
    {
        var root = Path.Combine(AppContext.BaseDirectory, "CrossBackendConformance", directory);
        return new GenerationRequest(new DefinitionBatch(Directory.GetFiles(root, "*.json")
            .OrderBy(static path => path, StringComparer.Ordinal)
            .Select(static path => new DefinitionInput(Path.GetFileName(path), File.ReadAllText(path)))
            .ToArray()));
    }

    private static (string Id, string Path, string Pointer, int? Line, int? Column, string Message)[] Normalize(IEnumerable<GenerationDiagnostic> diagnostics) =>
        diagnostics.Select(static item => (item.Id, item.Location?.Path ?? string.Empty, item.Location?.Pointer ?? string.Empty, item.Location?.Line, item.Location?.Column, item.Message)).ToArray();

    private static string Format(IEnumerable<GenerationDiagnostic> diagnostics) => string.Join(Environment.NewLine, diagnostics.Select(static item => $"{item.Id}: {item.Message}"));
}
