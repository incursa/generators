namespace Incursa.Generators.Tests;

using Incursa.Generators.Engine;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;
using Shouldly;
using System.Text;

public sealed class DeterministicEngineTests
{
    [Fact]
    public void Input_order_does_not_change_hashes_artifacts_or_manifest()
    {
        var first = Generate(new DefinitionInput("b.json", "{\r\n  \"id\": \"b\"\r\n}"), new DefinitionInput("a.json", "{\n  \"id\": \"a\"\n}"));
        var second = Generate(new DefinitionInput("a.json", "{\n  \"id\": \"a\"\n}"), new DefinitionInput("b.json", "{\n  \"id\": \"b\"\n}"));

        first.Success.ShouldBeTrue();
        first.InputHash.ShouldBe(second.InputHash);
        first.SemanticHash.ShouldBe(second.SemanticHash);
        first.OutputHash.ShouldBe(second.OutputHash);
        first.Artifacts.ShouldBe(second.Artifacts);
        GenerationManifest.FromResult(first).Serialize().ShouldBe(GenerationManifest.FromResult(second).Serialize());
    }

    [Fact]
    public void Capability_negotiation_fails_before_frontend_or_backend_execution()
    {
        var frontend = new TestFrontend();
        var backend = new TestBackend();
        var engine = new DeterministicGenerationEngine<TestModel>(frontend, backend);

        var result = engine.Generate(
            new GenerationRequest(new DefinitionBatch([new DefinitionInput("a.json", "{}")]), ["exact-rational"]),
            TestContext.Current.CancellationToken);

        result.Success.ShouldBeFalse();
        result.Diagnostics.Single().Id.ShouldBe("GENV2001");
        frontend.ExecutionCount.ShouldBe(0);
        backend.ExecutionCount.ShouldBe(0);
    }

    [Fact]
    public void Roslyn_and_materialized_adapters_preserve_payloads_and_check_drift()
    {
        var result = Generate(new DefinitionInput("a.json", "{\"id\":\"a\"}"));
        var directory = Path.Combine(Path.GetTempPath(), $"incursa-engine-{Guid.NewGuid():N}");
        try
        {
            var write = ArtifactMaterializer.Execute(directory, result, MaterializationMode.Write);
            write.Success.ShouldBeTrue();
            var check = ArtifactMaterializer.Execute(directory, result, MaterializationMode.Check);
            check.Success.ShouldBeTrue();

            var roslynSources = RoslynArtifactDelivery.PrepareSources(result);
            foreach (var source in roslynSources)
            {
                var path = Path.Combine(directory, source.Artifact.RelativePath);
                var materialized = File.ReadAllText(path).Replace("\r\n", "\n");
                materialized.ShouldContain("Incursa Generator v2 materialized source");
                materialized.ShouldContain($"Payload-SHA256: {source.Artifact.ContentHash}");
                materialized.EndsWith(source.Artifact.Content, StringComparison.Ordinal).ShouldBeTrue();
            }

            File.WriteAllText(Path.Combine(directory, roslynSources[0].Artifact.RelativePath), "drift");
            var drift = ArtifactMaterializer.Execute(directory, result, MaterializationMode.Check);
            drift.Success.ShouldBeFalse();
            drift.DriftedPaths.ShouldContain(roslynSources[0].Artifact.RelativePath);
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Delivery_policy_prevents_double_compilation()
    {
        Should.Throw<InvalidOperationException>(() => DeliveryPolicy.Validate(DeliveryMode.Roslyn | DeliveryMode.Materialized))
            .Message.ShouldContain("cannot both compile");
        Should.NotThrow(() => DeliveryPolicy.Validate(DeliveryMode.Roslyn));
        Should.NotThrow(() => DeliveryPolicy.Validate(DeliveryMode.Materialized));
    }

    [Fact]
    public void Selective_generation_is_explicit_deterministic_and_diagnoses_missing_inputs()
    {
        var definitions = new DefinitionBatch([new DefinitionInput("a.json", "a"), new DefinitionInput("b.json", "b")]);
        var engine = new DeterministicGenerationEngine<TestModel>(new TestFrontend(), new TestBackend());

        var selected = engine.Generate(new GenerationRequest(definitions, ["canonical-text"], ["b.json"]), TestContext.Current.CancellationToken);
        selected.Success.ShouldBeTrue();
        selected.Artifacts.Single().RelativePath.ShouldBe("b.g.cs");
        selected.InputHash.ShouldBe(new DefinitionBatch([new DefinitionInput("b.json", "b")]).ContentHash);

        var missing = engine.Generate(new GenerationRequest(definitions, ["canonical-text"], ["missing.json"]), TestContext.Current.CancellationToken);
        missing.Success.ShouldBeFalse();
        missing.Diagnostics.ShouldContain(static diagnostic => diagnostic.Id == "GENV2003");
    }

    [Fact]
    public void Roslyn_hint_names_remain_distinct_for_lossy_path_shapes()
    {
        var artifacts = new[]
        {
            new GeneratedArtifact("a/b.g.cs", "// one"),
            new GeneratedArtifact("a_b.g.cs", "// two"),
        };
        var result = new GenerationResult("2.0", "test", "1.0", "input", "semantic", "output", artifacts, []);

        var sources = RoslynArtifactDelivery.PrepareSources(result);
        sources.Select(static source => source.HintName).Distinct(StringComparer.Ordinal).Count().ShouldBe(2);
    }

    [Fact]
    public void Incremental_and_materialized_delivery_use_the_same_backend_artifact_bytes()
    {
        var input = new DefinitionInput("a.testv2", "{}");
        var expected = Generate(input).Artifacts.Single();
        var generator = new TestIncrementalGenerator();
        var compilation = CSharpCompilation.Create(
            "AdapterProbe",
            syntaxTrees: [],
            references: [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)]);
        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            generators: [generator.AsSourceGenerator()],
            additionalTexts: [new TestAdditionalText(input.LogicalPath, input.Content)]);

        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out _, out var diagnostics, TestContext.Current.CancellationToken);
        diagnostics.ShouldBeEmpty();
        var generated = driver.GetRunResult().GeneratedTrees.Single().GetText(TestContext.Current.CancellationToken).ToString();
        generated.ShouldBe(expected.Content);
    }

    [Fact]
    public void Portable_backend_matches_the_family_emitters_used_by_Roslyn()
    {
        var atomic = new DefinitionInput("value.atomic.json", """
            {"schemaVersion":"2.0","family":"atomic","id":"Fixtures.Value","storage":"string"}
            """);
        var catalog = new DefinitionInput("code.catalog.json", """
            {"schemaVersion":"2.0","family":"catalog","id":"Fixtures.Code","values":{"A":{"identity":"A"}}}
            """);
        var composite = new DefinitionInput("pair.composite.json", """
            {"schemaVersion":"2.0","family":"composite","id":"Fixtures.Pair","parts":[{"name":"left","type":"string"},{"name":"right","type":"int32"}],"encoding":{"delimiter":"|","escape":"backslash"}}
            """);
        var combined = GeneratePortable(new CSharpPortableBackend(), atomic, catalog, composite);
        var familyArtifacts = GeneratePortable(new CSharpAtomicValueBackend(), atomic).Artifacts
            .Concat(GeneratePortable(new CSharpCatalogValueBackend(), catalog).Artifacts)
            .Concat(GeneratePortable(new CSharpCompositeValueBackend(), composite).Artifacts)
            .OrderBy(static item => item.RelativePath, StringComparer.Ordinal)
            .ToArray();

        combined.Success.ShouldBeTrue(string.Join(Environment.NewLine, combined.Diagnostics.Select(static item => item.Message)));
        combined.Artifacts.ShouldBe(familyArtifacts);
    }

    [Fact]
    public void Portable_backend_negotiates_capabilities_per_family()
    {
        var definition = new DefinitionInput("value.atomic.json", """
            {"schemaVersion":"2.0","family":"atomic","id":"Fixtures.Value","storage":"string","capabilityProfile":{"name":"atomic.standard","version":"2.0","overrides":{"integrations.typeConverter":true}}}
            """);

        var result = GeneratePortable(new CSharpPortableBackend(), definition);

        result.Success.ShouldBeFalse();
        result.Artifacts.ShouldBeEmpty();
        result.Diagnostics.ShouldContain(static item => item.Id == "GENV2403");
    }

    [Fact]
    public void Incremental_adapter_preserves_engine_source_locations()
    {
        var generator = new DiagnosticIncrementalGenerator();
        var compilation = CSharpCompilation.Create(
            "DiagnosticProbe",
            syntaxTrees: [],
            references: [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)]);
        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            generators: [generator.AsSourceGenerator()],
            additionalTexts: [new TestAdditionalText("a.testv2", "{\n  x")]);

        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out _, out var diagnostics, TestContext.Current.CancellationToken);
        var diagnostic = diagnostics.Single(item => string.Equals(item.Id, "TEST001", StringComparison.Ordinal));
        diagnostic.Location.GetLineSpan().Path.ShouldBe("a.testv2");
        diagnostic.Location.GetLineSpan().StartLinePosition.ShouldBe(new LinePosition(1, 2));
    }

    [Theory]
    [InlineData("invalid.atomic.json", "{\n  \"schemaVersion\": \"2.0\",\n  \"family\": \"atomic\",\n  \"id\": \"not valid!\",\n  \"storage\": \"string\"\n}", "GENV2106", "\"id\"")]
    [InlineData("unknown.atomic.json", "{\n  \"schemaVersion\": \"2.0\",\n  \"family\": \"atomic\",\n  \"id\": \"Example.Value\",\n  \"storage\": \"string\",\n  \"unknown\": true\n}", "GENV2301", "\"unknown\"")]
    [InlineData("unsupported.atomic.json", "{\n  \"schemaVersion\": \"2.0\",\n  \"family\": \"atomic\",\n  \"id\": \"Example.Value\",\n  \"storage\": \"mystery\"\n}", "GENV2303", "\"storage\"")]
    [InlineData("duplicate.catalog.json", "{\n  \"schemaVersion\": \"2.0\",\n  \"family\": \"catalog\",\n  \"id\": \"Example.Code\",\n  \"values\": {\n    \"First\": { \"identity\": \"same\" },\n    \"Second\": { \"identity\": \"same\" }\n  }\n}", "GENV2304", "\"identity\"")]
    public void V2_adapter_reports_narrow_semantic_spans_and_emits_no_invalid_source(
        string path,
        string content,
        string diagnosticId,
        string expectedToken)
    {
        var result = RunV2(path, content);

        result.GeneratedTrees.ShouldBeEmpty();
        var diagnostic = result.Diagnostics.Single(item => string.Equals(item.Id, diagnosticId, StringComparison.Ordinal));
        diagnostic.Location.ShouldNotBe(Location.None);
        diagnostic.Location.GetLineSpan().Path.ShouldBe(path);
        content.Substring(diagnostic.Location.SourceSpan.Start, diagnostic.Location.SourceSpan.Length).ShouldBe(expectedToken);
    }

    [Fact]
    public void V2_adapter_maps_malformed_JSON_to_the_failure_position()
    {
        const string content = "{\n  \"schemaVersion\": \"2.0\",\n  \"family\": \"atomic\",";
        var result = RunV2("broken.atomic.json", content);

        result.GeneratedTrees.ShouldBeEmpty();
        var diagnostic = result.Diagnostics.Single(item => string.Equals(item.Id, "GENV2102", StringComparison.Ordinal));
        diagnostic.Location.GetLineSpan().Path.ShouldBe("broken.atomic.json");
        diagnostic.Location.SourceSpan.Start.ShouldBeGreaterThanOrEqualTo(content.Length - 1);
    }

    [Fact]
    public void V2_adapter_preserves_primary_and_related_locations_for_conflicting_inputs()
    {
        const string first = "{\"schemaVersion\":\"2.0\",\"family\":\"atomic\",\"id\":\"Example.Value\",\"storage\":\"string\"}";
        const string second = "{\"schemaVersion\":\"2.0\",\"family\":\"atomic\",\"id\":\"Example.Value\",\"storage\":\"int32\"}";
        var result = RunV2(("a.atomic.json", first), ("b.atomic.json", second));

        result.GeneratedTrees.ShouldBeEmpty();
        var diagnostic = result.Diagnostics.Single(item => string.Equals(item.Id, "GENV2108", StringComparison.Ordinal));
        diagnostic.Location.GetLineSpan().Path.ShouldBe("a.atomic.json");
        diagnostic.AdditionalLocations.Single().GetLineSpan().Path.ShouldBe("b.atomic.json");
        first.Substring(diagnostic.Location.SourceSpan.Start, diagnostic.Location.SourceSpan.Length).ShouldBe("\"id\"");
    }

    private static GenerationResult Generate(params DefinitionInput[] inputs)
    {
        var engine = new DeterministicGenerationEngine<TestModel>(new TestFrontend(), new TestBackend());
        return engine.Generate(new GenerationRequest(new DefinitionBatch(inputs), ["canonical-text"]));
    }

    private static GenerationResult GeneratePortable(IGenerationBackend<SemanticIrModel> backend, params DefinitionInput[] inputs) =>
        new DeterministicGenerationEngine<SemanticIrModel>(new SemanticIrFrontend(), backend)
            .Generate(new GenerationRequest(new DefinitionBatch(inputs)), TestContext.Current.CancellationToken);

    private static GeneratorDriverRunResult RunV2(string path, string content) => RunV2((path, content));

    private static GeneratorDriverRunResult RunV2(params (string Path, string Content)[] inputs)
    {
        var compilation = CSharpCompilation.Create(
            "V2DiagnosticProbe",
            syntaxTrees: [],
            references: [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)]);
        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            generators: [new V2DiagnosticIncrementalGenerator().AsSourceGenerator()],
            additionalTexts: inputs.Select(static item => (AdditionalText)new TestAdditionalText(item.Path, item.Content)));
        driver = driver.RunGenerators(compilation, TestContext.Current.CancellationToken);
        return driver.GetRunResult();
    }

    private sealed record TestModel(IReadOnlyList<string> Paths);

    private sealed class TestFrontend : IDefinitionFrontend<TestModel>
    {
        public int ExecutionCount { get; private set; }

        public SemanticDocument<TestModel>? ParseAndValidate(DefinitionBatch definitions, ICollection<GenerationDiagnostic> diagnostics, CancellationToken cancellationToken)
        {
            ExecutionCount++;
            var paths = definitions.Inputs.Select(static input => input.LogicalPath).ToArray();
            return new SemanticDocument<TestModel>(new TestModel(paths), "2.0", string.Join("\n", paths));
        }
    }

    private sealed class TestBackend : IGenerationBackend<TestModel>
    {
        public BackendCapabilityProfile Capabilities { get; } = new("test-csharp", "1.0", ["canonical-text"]);

        public int ExecutionCount { get; private set; }

        public IReadOnlyList<GeneratedArtifact> LowerAndEmit(SemanticDocument<TestModel> document, ICollection<GenerationDiagnostic> diagnostics, CancellationToken cancellationToken)
        {
            ExecutionCount++;
            return document.Value.Paths.Select(path => new GeneratedArtifact($"{Path.GetFileNameWithoutExtension(path)}.g.cs", $"// {path}\n")).Reverse().ToArray();
        }
    }

    private sealed class DiagnosticFrontend : IDefinitionFrontend<TestModel>
    {
        public SemanticDocument<TestModel>? ParseAndValidate(DefinitionBatch definitions, ICollection<GenerationDiagnostic> diagnostics, CancellationToken cancellationToken)
        {
            diagnostics.Add(new GenerationDiagnostic(
                "TEST001",
                GenerationDiagnosticSeverity.Error,
                "Mapped diagnostic",
                new SourceLocation("a.testv2", "/id", 2, 3)));
            return null;
        }
    }

    private sealed class DiagnosticIncrementalGenerator : IIncrementalGenerator
    {
        public void Initialize(IncrementalGeneratorInitializationContext context)
        {
            var engine = new DeterministicGenerationEngine<TestModel>(new DiagnosticFrontend(), new TestBackend());
            new RoslynIncrementalGenerationAdapter<TestModel>(engine, [".testv2"]).Initialize(context);
        }
    }

    private sealed class V2DiagnosticIncrementalGenerator : IIncrementalGenerator
    {
        public void Initialize(IncrementalGeneratorInitializationContext context)
        {
            var engine = new DeterministicGenerationEngine<SemanticIrModel>(new SemanticIrFrontend(), new V2DiagnosticBackend());
            new RoslynIncrementalGenerationAdapter<SemanticIrModel>(engine, [".atomic.json", ".catalog.json", ".composite.json"]).Initialize(context);
        }
    }

    private sealed class V2DiagnosticBackend : IGenerationBackend<SemanticIrModel>
    {
        public BackendCapabilityProfile Capabilities { get; } = new("diagnostic-test", "1.0", []);

        public IReadOnlyList<GeneratedArtifact> LowerAndEmit(
            SemanticDocument<SemanticIrModel> document,
            ICollection<GenerationDiagnostic> diagnostics,
            CancellationToken cancellationToken) => [new GeneratedArtifact("unexpected.g.cs", "// valid")];
    }

    private sealed class TestIncrementalGenerator : IIncrementalGenerator
    {
        public void Initialize(IncrementalGeneratorInitializationContext context)
        {
            var engine = new DeterministicGenerationEngine<TestModel>(new TestFrontend(), new TestBackend());
            new RoslynIncrementalGenerationAdapter<TestModel>(engine, [".testv2"], ["canonical-text"]).Initialize(context);
        }
    }

    private sealed class TestAdditionalText(string path, string content) : AdditionalText
    {
        public override string Path { get; } = path;

        public override SourceText GetText(CancellationToken cancellationToken = default) => SourceText.From(content, Encoding.UTF8);
    }
}
