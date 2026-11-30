namespace Incursa.Generators.Tests;

using Incursa.Generators.Engine;
using Incursa.Generators.TypeScript;
using Shouldly;

public sealed class TypeScriptJavaScriptBackendTests
{
    [Fact]
    public void Emits_deterministic_es2022_modules_and_matching_declarations_for_all_families()
    {
        var request = new GenerationRequest(new DefinitionBatch(ReadDefinitions()));
        var engine = new DeterministicGenerationEngine<SemanticIrModel>(new SemanticIrFrontend(), new TypeScriptJavaScriptBackend());

        var first = engine.Generate(request, TestContext.Current.CancellationToken);
        var repeated = engine.Generate(request, TestContext.Current.CancellationToken);

        first.Success.ShouldBeTrue(Format(first.Diagnostics));
        first.Diagnostics.ShouldBeEmpty();
        first.BackendId.ShouldBe("typescript-javascript.es2022");
        first.Artifacts.Count.ShouldBe(18);
        first.Artifacts.Count(static item => item.RelativePath.EndsWith(".g.mjs", StringComparison.Ordinal)).ShouldBe(9);
        first.Artifacts.Count(static item => item.RelativePath.EndsWith(".g.d.mts", StringComparison.Ordinal)).ShouldBe(9);
        first.Artifacts.Select(static item => (item.RelativePath, item.ContentHash)).ShouldBe(
            repeated.Artifacts.Select(static item => (item.RelativePath, item.ContentHash)));
        first.OutputHash.ShouldBe(repeated.OutputHash);

        var catalog = Artifact(first, "PortableCode.catalog.g.mjs");
        catalog.ShouldContain("export const Alpha = values[0]");
        catalog.ShouldContain("export function tryResolveHistorical");
        catalog.ShouldContain("export function match");
        catalog.ShouldContain("example:CREDITS");
        catalog.ShouldNotContain("import ", Case.Insensitive);
        catalog.ShouldNotContain("require(", Case.Insensitive);

        var atomic = Artifact(first, "IntegerSequence.atomic.g.mjs");
        atomic.ShouldContain("value = BigInt(value)");
        atomic.ShouldContain("JSON.parse(text)");
        Artifact(first, "IntegerSequence.atomic.g.d.mts").ShouldContain("bigint &");

        var exactDecimal = Artifact(first, "AreaValue.atomic.g.mjs");
        exactDecimal.ShouldContain("canonicalDecimal");
        exactDecimal.ShouldNotContain("parseFloat");

        var normalizedString = Artifact(first, "PortableValue.atomic.g.mjs");
        normalizedString.ShouldContain("new RegExp(\"^[A-Z]\\u002B$\", \"u\")");
        normalizedString.ShouldNotContain("new RegExp(\"\\u0022");

        var composite = Artifact(first, "PortablePair.composite.g.mjs");
        composite.ShouldContain("new TextEncoder()");
        composite.ShouldContain("function canonicalWideInteger");
        composite.ShouldContain("normalized[\"kind\"] = parsePart(0, raw[0])");
        Artifact(first, "PortablePair.composite.g.d.mts").ShouldContain("readonly sequence: bigint");
    }

    [Fact]
    public void Capability_profile_maps_exact_numbers_transforms_metadata_and_quantities()
    {
        var profile = new TypeScriptJavaScriptBackend().Capabilities;

        profile.BackendId.ShouldBe("typescript-javascript.es2022");
        profile.Capabilities.ShouldContain("value.numeric.fidelity.exact");
        profile.Capabilities.ShouldContain("value.transforms.fixed");
        profile.Capabilities.ShouldContain("value.transforms.affine");
        profile.Capabilities.ShouldContain("value.transforms.external");
        profile.Capabilities.ShouldContain("value.metadata.authorityIdentities");
        profile.Capabilities.ShouldContain("value.metadata.deprecationHistory");
        profile.Capabilities.ShouldContain("value.quantity.dimensions");
        profile.Capabilities.ShouldContain("value.quantity.compatibility");
    }

    [Fact]
    public void Exact_transform_and_quantity_contracts_are_emitted_without_numeric_coercion()
    {
        var semanticRoot = Path.Combine(AppContext.BaseDirectory, "ReferenceDataFixtures", "Readiness", "semantic");
        var transforms = Generate(Directory.GetFiles(semanticRoot, "*.json").Select(static path =>
            new DefinitionInput(Path.GetFileName(path), File.ReadAllText(path))).ToArray());
        var scaled = Artifact(transforms, "Scaled.atomic.g.mjs");
        scaled.ShouldContain("kind: \"rational\", numerator: \"1\", denominator: \"100\"");
        scaled.ShouldContain("kind: \"decimal\", coefficient: \"125\", scale: 3");
        scaled.ShouldContain("kind: \"integer\", value: \"32\"");
        scaled.ShouldContain("kind: \"affine\"");

        var quantityPath = Path.Combine(AppContext.BaseDirectory, "SchemaV2", "Examples", "quantity.atomic.json");
        var quantity = Generate([new DefinitionInput("quantity.atomic.json", File.ReadAllText(quantityPath))]);
        var spatial = Artifact(quantity, "SpatialLength.atomic.g.mjs");
        spatial.ShouldContain("kind: \"spatial.length\"");
        spatial.ShouldContain("space: freeze({ numerator: \"1\", denominator: \"1\" })");
        spatial.ShouldContain("compatibleKinds: [\"spatial.distance\"]");
    }

    [Fact]
    public void Colliding_lowered_module_names_report_a_stable_source_diagnostic()
    {
        var first = Atomic("One-Two", "string");
        var second = Atomic("One_Two", "string");
        var result = new DeterministicGenerationEngine<SemanticIrModel>(new SemanticIrFrontend(), new TypeScriptJavaScriptBackend())
            .Generate(new GenerationRequest(new DefinitionBatch(
            [
                new DefinitionInput("one.atomic.json", first),
                new DefinitionInput("two.atomic.json", second),
            ])), TestContext.Current.CancellationToken);

        result.Success.ShouldBeFalse();
        var diagnostic = result.Diagnostics.ShouldHaveSingleItem();
        diagnostic.Id.ShouldBe("GENV2601");
        diagnostic.Location.ShouldNotBeNull().Path.ShouldBe("two.atomic.json");
        diagnostic.Message.ShouldContain("same TypeScript module");
    }

    [Fact]
    public void Backend_specific_name_collisions_and_unrepresentable_defaults_are_diagnosed()
    {
        const string reservedMember = """
            {"schemaVersion":"2.0","family":"catalog","id":"Fixtures.Reserved","values":{"parse":{"identity":"P"}}}
            """;
        var catalog = Run(new DefinitionInput("reserved.catalog.json", reservedMember));
        catalog.Success.ShouldBeFalse();
        catalog.Diagnostics.Any(item => string.Equals(item.Id, "GENV2603", StringComparison.Ordinal) && item.Location is not null && string.Equals(item.Location.Path, "reserved.catalog.json", StringComparison.Ordinal)).ShouldBeTrue();

        const string stringDefault = """
            {"schemaVersion":"2.0","family":"atomic","id":"Fixtures.StringDefault","storage":"string","defaultBehavior":"storageDefault"}
            """;
        var atomic = Run(new DefinitionInput("default.atomic.json", stringDefault));
        atomic.Success.ShouldBeFalse();
        atomic.Diagnostics.Any(item => string.Equals(item.Id, "GENV2613", StringComparison.Ordinal) && item.Location is not null && string.Equals(item.Location.Pointer, "/defaultBehavior", StringComparison.Ordinal)).ShouldBeTrue();

        const string integerDefault = """
            {"schemaVersion":"2.0","family":"atomic","id":"Fixtures.IntegerDefault","storage":"int32","defaultBehavior":"storageDefault"}
            """;
        Artifact(Run(new DefinitionInput("integer.atomic.json", integerDefault)), "IntegerDefault.atomic.g.mjs")
            .ShouldContain("export const defaultValue = 0;");

        const string csharpIntegration = """
            {"schemaVersion":"2.0","family":"atomic","id":"Fixtures.CSharpIntegration","storage":"int32","capabilityProfile":{"name":"atomic.standard","version":"2.0","overrides":{"integrations.typeConverter":true}}}
            """;
        var unsupported = Run(new DefinitionInput("integration.atomic.json", csharpIntegration));
        unsupported.Success.ShouldBeFalse();
        unsupported.Diagnostics.Any(item => string.Equals(item.Id, "GENV2403", StringComparison.Ordinal) && item.Message.Contains("typeConverter", StringComparison.Ordinal)).ShouldBeTrue();
    }

    private static string Artifact(GenerationResult result, string suffix) => result.Artifacts
        .Single(item => item.RelativePath.EndsWith(suffix, StringComparison.Ordinal))
        .Content;

    private static GenerationResult Generate(IReadOnlyList<DefinitionInput> inputs)
    {
        var result = new DeterministicGenerationEngine<SemanticIrModel>(new SemanticIrFrontend(), new TypeScriptJavaScriptBackend())
            .Generate(new GenerationRequest(new DefinitionBatch(inputs)), TestContext.Current.CancellationToken);
        result.Success.ShouldBeTrue(Format(result.Diagnostics));
        return result;
    }

    private static GenerationResult Run(params DefinitionInput[] inputs) =>
        new DeterministicGenerationEngine<SemanticIrModel>(new SemanticIrFrontend(), new TypeScriptJavaScriptBackend())
            .Generate(new GenerationRequest(new DefinitionBatch(inputs)), TestContext.Current.CancellationToken);

    private static IReadOnlyList<DefinitionInput> ReadDefinitions() => Directory
        .GetFiles(Path.Combine(AppContext.BaseDirectory, "ReferenceDataFixtures", "Definitions"), "*.json", SearchOption.TopDirectoryOnly)
        .OrderBy(static path => path, StringComparer.Ordinal)
        .Select(static path => new DefinitionInput(Path.GetFileName(path), File.ReadAllText(path)))
        .ToArray();

    private static string Atomic(string id, string primitive) => $$"""
        {
          "$schema": "https://schemas.incursa.dev/generator/v2/atomic.schema.json",
          "schemaVersion": "2.0",
          "family": "atomic",
          "id": "{{id}}",
          "storage": "{{primitive}}",
          "validation": {},
          "normalization": []
        }
        """;

    private static string Format(IEnumerable<GenerationDiagnostic> diagnostics) =>
        string.Join(Environment.NewLine, diagnostics.Select(static item => $"{item.Id}: {item.Message}"));
}
