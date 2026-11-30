namespace Incursa.Generators.Tests;

using System.Reflection;
using System.Text.Json;
using Incursa.Generators.Engine;
using Json.Schema;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;
using Shouldly;

public sealed class ReferenceDataReadinessFixtureTests
{
    [Fact]
    public void Representative_fixtures_have_identical_source_generator_and_materialized_semantics()
    {
        var inputs = ReadDefinitions();
        var generated = new DeterministicGenerationEngine<SemanticIrModel>(new SemanticIrFrontend(), new CSharpPortableBackend())
            .Generate(new GenerationRequest(new DefinitionBatch(inputs)), TestContext.Current.CancellationToken);
        generated.Success.ShouldBeTrue(string.Join(Environment.NewLine, generated.Diagnostics.Select(static item => item.Message)));
        generated.Diagnostics.ShouldBeEmpty();
        generated.Artifacts.Count.ShouldBe(9);

        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            generators:
            [
                new CatalogValueSourceGenerator().AsSourceGenerator(),
                new AtomicValueSourceGenerator().AsSourceGenerator(),
                new CompositeValueSourceGenerator().AsSourceGenerator(),
            ],
            additionalTexts: inputs.Select(static input => (AdditionalText)new InMemoryAdditionalText(input.LogicalPath, input.Content)));
        driver = driver.RunGeneratorsAndUpdateCompilation(EmptyCompilation(), out var updated, out var diagnostics, TestContext.Current.CancellationToken);

        diagnostics.ShouldBeEmpty();
        updated.GetDiagnostics(TestContext.Current.CancellationToken).Where(static item => item.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
        var sourceGenerated = driver.GetRunResult().Results
            .SelectMany(static result => result.GeneratedSources)
            .Select(static item => item.SourceText.ToString())
            .OrderBy(static item => item, StringComparer.Ordinal)
            .ToArray();
        sourceGenerated.ShouldBe(generated.Artifacts.Select(static item => item.Content).OrderBy(static item => item, StringComparer.Ordinal).ToArray());

        var materialized = ReadMaterializedSources();
        materialized.Count.ShouldBe(9);
        foreach (var artifact in generated.Artifacts)
        {
            var source = materialized.Single(item => item.Path.EndsWith(artifact.RelativePath, StringComparison.Ordinal));
            source.Content.ShouldContain($"// Payload-SHA256: {artifact.ContentHash}");
        }

        CompileAndInvoke(sourceGenerated, Extension, Probe);
        CompileAndInvoke(materialized.Select(static item => item.Content), Extension, Probe);
    }

    [Fact]
    public void Checked_in_fixture_manifest_is_complete_deterministic_and_path_portable()
    {
        var manifestText = File.ReadAllText(Path.Combine(FixtureRoot(), "Generated", GenerationManifest.FileName));
        using var manifest = JsonDocument.Parse(manifestText);
        var document = manifest.RootElement;

        document.GetProperty("Version").GetInt32().ShouldBe(2);
        document.GetProperty("SelectedScope").GetArrayLength().ShouldBe(9);
        document.GetProperty("Inputs").GetArrayLength().ShouldBe(9);
        document.GetProperty("Definitions").GetArrayLength().ShouldBe(9);
        document.GetProperty("Artifacts").GetArrayLength().ShouldBe(9);
        manifestText.ShouldNotContain("C:\\", Case.Insensitive);
        manifestText.ShouldNotContain("timestamp", Case.Insensitive);
    }

    [Fact]
    public void Exact_number_and_transform_fixture_preserves_fidelity_and_requires_backend_capabilities()
    {
        var inputs = new DefinitionBatch(ReadJsonInputs(Path.Combine(FixtureRoot(), "Readiness", "semantic")));
        var diagnostics = new List<GenerationDiagnostic>();
        var document = new SemanticIrFrontend().ParseAndValidate(inputs, diagnostics, TestContext.Current.CancellationToken);
        diagnostics.ShouldBeEmpty();
        var scaled = document.ShouldNotBeNull().Value.Definitions.Single(static item => string.Equals(item.Id, "Fixtures.Transform.Scaled", StringComparison.Ordinal));
        var rational = scaled.Transforms.Single(static item => string.Equals(item.Name, "rational", StringComparison.Ordinal));
        var exactDecimal = scaled.Transforms.Single(static item => string.Equals(item.Name, "decimal", StringComparison.Ordinal));
        var affine = scaled.Transforms.Single(static item => string.Equals(item.Name, "affine", StringComparison.Ordinal));
        rational.Scale!.Numerator.ShouldBe("1");
        rational.Scale!.Denominator.ShouldBe("100");
        exactDecimal.Scale!.Coefficient.ShouldBe("125");
        exactDecimal.Scale!.Scale.ShouldBe(3);
        affine.Offset!.Value.ShouldBe("32");

        var result = new DeterministicGenerationEngine<SemanticIrModel>(new SemanticIrFrontend(), new CSharpPortableBackend())
            .Generate(new GenerationRequest(inputs), TestContext.Current.CancellationToken);
        result.Success.ShouldBeFalse();
        result.Artifacts.ShouldBeEmpty();
        result.Diagnostics.ShouldContain(item => item.Id == "GENV2403" || item.Id == "GENV2406");
    }

    [Fact]
    public void Backend_specific_naming_is_confined_to_validated_backend_profiles()
    {
        var schemaRoot = Path.Combine(AppContext.BaseDirectory, "SchemaV2");
        var registry = new SchemaRegistry();
        var options = new BuildOptions { SchemaRegistry = registry };
        _ = JsonSchema.FromFile(Path.Combine(schemaRoot, "common.schema.json"), options);
        var schema = JsonSchema.FromFile(Path.Combine(schemaRoot, "backend-profile.schema.json"), options);
        var profileRoot = Path.Combine(FixtureRoot(), "Readiness", "profiles");

        foreach (var path in Directory.GetFiles(profileRoot, "*.json", SearchOption.TopDirectoryOnly))
        {
            using var profile = JsonDocument.Parse(File.ReadAllText(path));
            schema.Evaluate(profile.RootElement, new EvaluationOptions { OutputFormat = OutputFormat.List }).IsValid.ShouldBeTrue(Path.GetFileName(path));
            profile.RootElement.GetProperty("naming").ValueKind.ShouldBe(JsonValueKind.Object);
        }

        foreach (var input in ReadDefinitions())
        {
            using var definition = JsonDocument.Parse(input.Content);
            definition.RootElement.TryGetProperty("naming", out _).ShouldBeFalse(input.LogicalPath);
        }
    }

    private const string Extension = """
        namespace Examples;
        public readonly partial struct PortableCode
        {
            public bool IsSynthetic => Authority == "example";
        }
        """;

    private const string Probe = """
        namespace Examples;
        public static class ReferenceDataFixtureProbe
        {
            public static void Run()
            {
                if (System.Runtime.CompilerServices.Unsafe.SizeOf<PortableCode>() != 4 || default(PortableCode).IsDefined) throw new System.Exception("catalog layout/default");
                if (PortableCode.Parse(" alpha ") != PortableCode.Alpha || PortableCode.Alpha.Value != "XAA") throw new System.Exception("canonical parse");
                if (PortableCode.TryParse("X-ALPHA", out _) || !PortableCode.TryResolveHistorical("x-alpha", out var historical) || historical != PortableCode.Alpha) throw new System.Exception("historical identity role");
                if (!PortableCode.TryResolveAuthorityIdentity("example", "code", "001", out var authority) || authority != PortableCode.Alpha) throw new System.Exception("authority identity");
                if (!PortableCode.Legacy.IsDeprecated || PortableCode.Legacy.Replacement != PortableCode.Alpha || !PortableCode.Unknown.IsUnknown) throw new System.Exception("lifecycle metadata");
                if (PortableCode.Alpha.NumericCode != 1 || PortableCode.Alpha.MinorUnit != 2 || !PortableCode.Alpha.Standard || !PortableCode.Alpha.IsSynthetic) throw new System.Exception("static metadata");
                if (PortableCode.Search("primary").Count != 1 || PortableCode.AllValues.Count != 4) throw new System.Exception("discovery");
                var customJson = System.Text.Json.JsonSerializer.Serialize(PortableCode.Custom);
                if (customJson != "\"example:CREDITS\"" || System.Text.Json.JsonSerializer.Deserialize<PortableCode>(customJson) != PortableCode.Custom) throw new System.Exception("catalog JSON");

                if (PortableValue.Create(" abc ").Value != "ABC" || PortableValue.TryCreate("1", out _)) throw new System.Exception("string atomic");
                if (LengthValue.Create(1.25m).Value != 1.25m || AreaValue.Create(2.5m).Value != 2.5m) throw new System.Exception("numeric atomics");
                if (LengthValue.TryCreate(-1m, out _) || AreaValue.TryCreate(-1m, out _)) throw new System.Exception("numeric validation");
                if (DurationValue.Parse("01:02:03").ToString() != "01:02:03") throw new System.Exception("duration atomic");
                if (!BooleanFlag.Parse("true").Value || IntegerSequence.Parse("42").Value != 42L || IntegerSequence.TryCreate(0L, out _)) throw new System.Exception("bool/integer atomics");
                var guid = GuidToken.Parse("12345678-1234-1234-1234-123456789abc");
                if (guid.ToString() != "12345678-1234-1234-1234-123456789abc") throw new System.Exception("guid atomic");

                var composite = PortablePair.Create(" kind~with delimiter ", 42, "");
                if (composite.Value != "1~kind%7Ewith%20delimiter~42~" || PortablePair.Parse(composite.Value) != composite) throw new System.Exception("composite canonical identity");
                var compositeJson = System.Text.Json.JsonSerializer.Serialize(composite);
                if (System.Text.Json.JsonSerializer.Deserialize<PortablePair>(compositeJson) != composite) throw new System.Exception("composite JSON");
            }
        }
        """;

    private static IReadOnlyList<DefinitionInput> ReadDefinitions() => Directory
        .GetFiles(Path.Combine(FixtureRoot(), "Definitions"), "*.json", SearchOption.TopDirectoryOnly)
        .OrderBy(static path => path, StringComparer.Ordinal)
        .Select(static path => new DefinitionInput(Path.GetFileName(path), File.ReadAllText(path)))
        .ToArray();

    private static IReadOnlyList<(string Path, string Content)> ReadMaterializedSources() => Directory
        .GetFiles(Path.Combine(FixtureRoot(), "Generated"), "*.g.cs", SearchOption.AllDirectories)
        .OrderBy(static path => path, StringComparer.Ordinal)
        .Select(static path => (path.Replace('\\', '/'), File.ReadAllText(path)))
        .ToArray();

    private static string FixtureRoot() => Path.Combine(AppContext.BaseDirectory, "ReferenceDataFixtures");

    private static IReadOnlyList<DefinitionInput> ReadJsonInputs(string root) => Directory
        .GetFiles(root, "*.json", SearchOption.TopDirectoryOnly)
        .OrderBy(static path => path, StringComparer.Ordinal)
        .Select(static path => new DefinitionInput(Path.GetFileName(path), File.ReadAllText(path)))
        .ToArray();

    private static CSharpCompilation EmptyCompilation() => CSharpCompilation.Create(
        "ReferenceDataFixture",
        references: PlatformReferences(),
        options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, optimizationLevel: OptimizationLevel.Release));

    private static IEnumerable<MetadataReference> PlatformReferences() => ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
        .Split(Path.PathSeparator)
        .Select(static path => MetadataReference.CreateFromFile(path));

    private static void CompileAndInvoke(IEnumerable<string> generated, params string[] additionalSources)
    {
        var compilation = CSharpCompilation.Create(
            "ReferenceDataFixture_" + Guid.NewGuid().ToString("N"),
            generated.Concat(additionalSources).Select(static source => CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest))),
            PlatformReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, optimizationLevel: OptimizationLevel.Release));
        using var stream = new MemoryStream();
        var emit = compilation.Emit(stream);
        emit.Success.ShouldBeTrue(string.Join(Environment.NewLine, emit.Diagnostics));
        var assembly = Assembly.Load(stream.ToArray());
        assembly.GetType("Examples.ReferenceDataFixtureProbe", throwOnError: true)!.GetMethod("Run", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null);
    }

    private sealed class InMemoryAdditionalText(string path, string content) : AdditionalText
    {
        public override string Path { get; } = path;

        public override SourceText GetText(CancellationToken cancellationToken = default) => SourceText.From(content);
    }
}
