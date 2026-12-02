namespace Incursa.Generators.Tests;

using System.Reflection;
using Incursa.Generators.Engine;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;
using Shouldly;

public sealed class CompositeValueGenerationTests
{
    [Fact]
    public void Percent_encoding_round_trips_unicode_empty_optional_parts_and_scalar_json()
    {
        const string definition = """
            {
              "schemaVersion":"2.0",
              "family":"composite",
              "id":"Fixtures.Composite.QualifiedCode",
              "parts":[
                {"name":"authority","type":"string"},
                {"name":"number","type":"int32"},
                {"name":"qualifier","type":"string","optional":true}
              ],
              "encoding":{
                "kind":"delimited","delimiter":":","escape":"percent","version":"1",
                "ordering":"definition","normalization":"trim","maximumLength":128,
                "jsonRepresentation":"scalar"
              }
            }
            """;
        const string extension = """
            namespace Fixtures.Composite;
            public readonly partial struct QualifiedCode
            {
                public bool IsPrimary => Number == 42;
            }
            """;
        const string probe = """
            namespace Fixtures.Composite;
            public static class PercentProbe
            {
                public static void Run()
                {
                    if (default(QualifiedCode).IsDefined) throw new System.Exception("default must be invalid");
                    try { _ = default(QualifiedCode).Value; throw new System.Exception("undefined Value did not fail"); }
                    catch (System.InvalidOperationException) { }
                    try { _ = System.Text.Json.JsonSerializer.Serialize(default(QualifiedCode)); throw new System.Exception("undefined JSON did not fail"); }
                    catch (System.InvalidOperationException) { }
                    var value = QualifiedCode.Create(" A:B/é ", 42, "");
                    if (value.Value != "1:A%3AB%2F%C3%A9:42:" || !value.IsPrimary) throw new System.Exception("canonical percent encoding failed: " + value.Value);
                    if (QualifiedCode.Parse(value.Value) != value) throw new System.Exception("round trip failed");
                    if (QualifiedCode.TryParse("2:A:42", out var forward) || forward.IsDefined) throw new System.Exception("forward version accepted");
                    if (QualifiedCode.TryParse("1:%41:42", out _)) throw new System.Exception("noncanonical percent spelling accepted");
                    if (QualifiedCode.TryParse("1:%ZZ:42", out _)) throw new System.Exception("malformed percent spelling accepted");
                    var json = System.Text.Json.JsonSerializer.Serialize(value);
                    if (json != "\"1:A%3AB%2F%C3%A9:42:\"") throw new System.Exception("scalar JSON failed: " + json);
                    if (System.Text.Json.JsonSerializer.Deserialize<QualifiedCode>(json) != value) throw new System.Exception("scalar JSON round trip failed");
                    var map = new System.Collections.Generic.Dictionary<QualifiedCode, int> { [value] = 7 };
                    if (System.Text.Json.JsonSerializer.Deserialize<System.Collections.Generic.Dictionary<QualifiedCode, int>>(System.Text.Json.JsonSerializer.Serialize(map))![value] != 7) throw new System.Exception("property-name JSON failed");
                }
            }
            """;

        CompileAndInvoke(GenerateComposite(("qualified.composite.json", definition)), extension, probe, "Fixtures.Composite.PercentProbe");
    }

    [Fact]
    public void Backslash_encoding_rejects_collisions_gaps_malformed_input_and_noncanonical_numbers()
    {
        const string definition = """
            {
              "schemaVersion":"2.0","family":"composite","id":"Fixtures.Composite.RouteKey",
              "parts":[
                {"name":"route","type":"string"},
                {"name":"sequence","type":"int32","optional":true},
                {"name":"note","type":"string","optional":true}
              ],
              "encoding":{"kind":"delimited","delimiter":"|","escape":"backslash","maximumLength":64}
            }
            """;
        const string noEscape = """
            {
              "schemaVersion":"2.0","family":"composite","id":"Fixtures.Composite.StrictPair",
              "parts":[{"name":"left","type":"string"},{"name":"right","type":"string"}],
              "encoding":{"kind":"delimited","delimiter":"|","escape":"none"}
            }
            """;
        const string probe = """
            namespace Fixtures.Composite;
            public static class EscapeProbe
            {
                public static void Run()
                {
                    var value = RouteKey.Create("a|b\\c", 7, "");
                    if (value.Value != "a\\|b\\\\c|7|") throw new System.Exception("backslash encoding failed: " + value.Value);
                    if (RouteKey.Parse(value.Value) != value) throw new System.Exception("backslash round trip failed");
                    if (RouteKey.TryCreate("a", null, "later", out _)) throw new System.Exception("optional gap accepted");
                    if (RouteKey.TryParse("a\\q|7", out _)) throw new System.Exception("unknown escape accepted");
                    if (RouteKey.TryParse("a|007", out _)) throw new System.Exception("noncanonical number accepted");
                    if (RouteKey.TryCreate(new string('x', 65), null, null, out _)) throw new System.Exception("maximum length ignored");
                    if (StrictPair.TryCreate("a|b", "c", out _)) throw new System.Exception("unescaped delimiter collision accepted");
                }
            }
            """;

        CompileAndInvoke(GenerateComposite(("route.composite.json", definition), ("strict.composite.json", noEscape)), probe, "Fixtures.Composite.EscapeProbe");
    }

    [Fact]
    public void Generated_atomic_parts_and_structured_json_preserve_canonical_identity()
    {
        const string atomic = """
            {
              "schemaVersion":"2.0","family":"atomic","id":"Fixtures.Composite.RegionCode",
              "storage":"string","normalization":["trim","upperInvariant"],"validation":{"pattern":"^[A-Z]{2}$"}
            }
            """;
        const string composite = """
            {
              "schemaVersion":"2.0","family":"composite","id":"Fixtures.Composite.ScopedSequence",
              "parts":[
                {"name":"region","type":{"definition":"Fixtures.Composite.RegionCode"}},
                {"name":"sequence","type":"uint64"},
                {"name":"effective","type":"date","optional":true}
              ],
              "encoding":{"kind":"delimited","delimiter":"/","escape":"percent","version":"v1","jsonRepresentation":"structured"}
            }
            """;
        const string probe = """
            namespace Fixtures.Composite;
            public static class StructuredProbe
            {
                public static void Run()
                {
                    if (ScopedSequence.TryCreate(default, 9, null, out _)) throw new System.Exception("undefined atomic accepted");
                    var value = ScopedSequence.Create(RegionCode.Create(" us "), 9, new System.DateOnly(2026, 11, 30));
                    if (value.Value != "v1/US/9/2026-11-30") throw new System.Exception("atomic composite identity failed: " + value.Value);
                    var json = System.Text.Json.JsonSerializer.Serialize(value);
                    if (!json.Contains("\"region\":\"US\"", System.StringComparison.Ordinal) || !json.Contains("\"sequence\":9", System.StringComparison.Ordinal)) throw new System.Exception("structured JSON shape failed: " + json);
                    var roundTrip = System.Text.Json.JsonSerializer.Deserialize<ScopedSequence>(json);
                    if (roundTrip != value || roundTrip.Value != value.Value) throw new System.Exception("structured JSON round trip failed");
                    if (ScopedSequence.TryParse("v2/US/9/2026-11-30", out _)) throw new System.Exception("unknown version accepted");
                }
            }
            """;

        var atomicSources = GenerateAtomic(("region.atomic.json", atomic));
        var compositeSources = GenerateComposite(("region.atomic.json", atomic), ("scoped.composite.json", composite));
        CompileAndInvoke(atomicSources.Concat(compositeSources).ToArray(), probe, "Fixtures.Composite.StructuredProbe");
    }

    [Fact]
    public void Generated_catalog_parts_preserve_typed_member_identity()
    {
        const string catalog = """
            {
              "schemaVersion":"2.0","family":"catalog","id":"Fixtures.Composite.MassUnit",
              "values":{
                "Kilogram":{"identity":"urn:unit:kilogram"},
                "Pound":{"identity":"urn:unit:pound"}
              }
            }
            """;
        const string composite = """
            {
              "schemaVersion":"2.0","family":"composite","id":"Fixtures.Composite.Mass",
              "parts":[
                {"name":"amount","type":"decimal"},
                {"name":"unit","type":{"definition":"Fixtures.Composite.MassUnit"}}
              ],
              "encoding":{"kind":"delimited","delimiter":"|","escape":"percent","version":"1","jsonRepresentation":"structured"}
            }
            """;
        const string probe = """
            namespace Fixtures.Composite;
            public static class CatalogPartProbe
            {
                public static void Run()
                {
                    var value = Mass.Create(12.5m, MassUnit.Pound);
                    if (value.Amount != 12.5m || value.Unit != MassUnit.Pound) throw new System.Exception("typed catalog part failed");
                    if (Mass.Parse(value.Value) != value) throw new System.Exception("catalog composite round trip failed");
                    var json = System.Text.Json.JsonSerializer.Serialize(value);
                    var roundTrip = System.Text.Json.JsonSerializer.Deserialize<Mass>(json);
                    if (roundTrip != value || roundTrip.Unit != MassUnit.Pound) throw new System.Exception("catalog composite JSON failed");
                }
            }
            """;

        var result = RunPortable(
            ("mass-unit.catalog.json", catalog),
            ("mass.composite.json", composite));
        result.Diagnostics.ShouldBeEmpty();
        result.Success.ShouldBeTrue();
        CompileAndInvoke(result.Artifacts.Select(static item => item.Content).ToArray(), probe, "Fixtures.Composite.CatalogPartProbe");
    }

    [Fact]
    public void Composite_materialization_and_source_generation_are_equivalent_and_deterministic()
    {
        const string definition = """
            {"schemaVersion":"2.0","family":"composite","id":"Fixtures.Composite.Pair","parts":[{"name":"left","type":"string"},{"name":"right","type":"guid"}],"encoding":{"kind":"delimited","delimiter":"::","escape":"percent"}}
            """;
        var first = RunComposite(("pair.composite.json", definition));
        var second = RunComposite(("pair.composite.json", definition));
        first.Success.ShouldBeTrue();
        first.OutputHash.ShouldBe(second.OutputHash);
        var materialized = first.Artifacts.ShouldHaveSingleItem().Content;

        var compilation = EmptyCompilation();
        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            generators: [new CompositeValueSourceGenerator().AsSourceGenerator()],
            additionalTexts: [new InMemoryAdditionalText("pair.composite.json", definition)]);
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var updated, out var diagnostics, TestContext.Current.CancellationToken);
        diagnostics.ShouldBeEmpty();
        var generated = driver.GetRunResult().Results.Single().GeneratedSources.ShouldHaveSingleItem().SourceText.ToString();
        generated.ShouldBe(materialized);
        updated.GetDiagnostics(TestContext.Current.CancellationToken).Where(static item => item.Severity is DiagnosticSeverity.Error or DiagnosticSeverity.Warning).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("{\"schemaVersion\":\"2.0\",\"family\":\"composite\",\"id\":\"Fixtures.Bad\",\"parts\":[{\"name\":\"x\",\"type\":{\"primitive\":\"string\",\"nullable\":true}}],\"encoding\":{\"kind\":\"delimited\",\"delimiter\":\":\"}}", "/parts/0/type")]
    [InlineData("{\"schemaVersion\":\"2.0\",\"family\":\"composite\",\"id\":\"Fixtures.Bad\",\"parts\":[{\"name\":\"x\",\"type\":\"string\"}],\"encoding\":{\"kind\":\"delimited\",\"delimiter\":\"\\\\\",\"escape\":\"backslash\"}}", "/encoding/delimiter")]
    public void Invalid_encoding_contracts_report_source_addressable_diagnostics(string definition, string pointer)
    {
        var result = RunComposite(("bad.composite.json", definition));
        result.Success.ShouldBeFalse();
        result.Artifacts.ShouldBeEmpty();
        result.Diagnostics.Any(item => string.Equals(item.Id, "GENV2323", StringComparison.Ordinal) && item.Location is not null && string.Equals(item.Location.Pointer, pointer, StringComparison.Ordinal)).ShouldBeTrue();
    }

    [Fact]
    public void CSharp_part_name_collisions_are_diagnosed_before_emission()
    {
        const string definition = """
            {"schemaVersion":"2.0","family":"composite","id":"Fixtures.Composite.Collision","parts":[{"name":"a-b","type":"string"},{"name":"a_b","type":"string"}],"encoding":{"kind":"delimited","delimiter":":"}}
            """;
        var result = RunComposite(("collision.composite.json", definition));
        result.Success.ShouldBeFalse();
        result.Artifacts.ShouldBeEmpty();
        result.Diagnostics.Any(item => string.Equals(item.Id, "GENV2531", StringComparison.Ordinal) && item.RelatedLocations?.Count == 1).ShouldBeTrue();
    }

    [Fact]
    public void Composite_modern_interfaces_compile_and_format_canonical_value()
    {
        const string definition = """
            {"schemaVersion":"2.0","family":"composite","id":"Fixtures.Composite.ModernPair",
             "capabilityProfile":{"name":"composite.standard","version":"2.0","overrides":{"formatting.span":true}},
             "parts":[{"name":"left","type":"string"},{"name":"right","type":"string"}],
             "encoding":{"kind":"delimited","delimiter":":"}}
            """;
        var target = new CSharpTargetCapabilities(true, true, true, true);
        var engine = new DeterministicGenerationEngine<SemanticIrModel>(new SemanticIrFrontend(), new CSharpCompositeValueBackend(target));
        var result = engine.Generate(new GenerationRequest(new DefinitionBatch([new DefinitionInput("modern.composite.json", definition)])));
        result.Diagnostics.ShouldBeEmpty();
        const string probe = """
            namespace Fixtures.Composite;
            public static class ModernCompositeProbe
            {
                public static void Run()
                {
                    var value = ModernPair.Parse(System.MemoryExtensions.AsSpan("A:B"), null);
                    System.Span<char> chars = stackalloc char[3];
                    if (!value.TryFormat(chars, out var count, default, null) || count != 3) throw new System.Exception("format failed");
                }
            }
            """;
        CompileAndInvoke(result.Artifacts.Select(static item => item.Content).ToArray(), probe, "Fixtures.Composite.ModernCompositeProbe");
    }

    private static IReadOnlyList<string> GenerateComposite(params (string Path, string Content)[] inputs)
    {
        var result = RunComposite(inputs);
        result.Diagnostics.ShouldBeEmpty();
        result.Success.ShouldBeTrue();
        return result.Artifacts.Select(static item => item.Content).ToArray();
    }

    private static IReadOnlyList<string> GenerateAtomic(params (string Path, string Content)[] inputs)
    {
        var engine = new DeterministicGenerationEngine<SemanticIrModel>(new SemanticIrFrontend(), new CSharpAtomicValueBackend());
        var result = engine.Generate(new GenerationRequest(new DefinitionBatch(inputs.Select(static item => new DefinitionInput(item.Path, item.Content)))));
        result.Diagnostics.ShouldBeEmpty();
        result.Success.ShouldBeTrue();
        return result.Artifacts.Select(static item => item.Content).ToArray();
    }

    private static GenerationResult RunComposite(params (string Path, string Content)[] inputs)
    {
        var engine = new DeterministicGenerationEngine<SemanticIrModel>(new SemanticIrFrontend(), new CSharpCompositeValueBackend());
        return engine.Generate(new GenerationRequest(new DefinitionBatch(inputs.Select(static item => new DefinitionInput(item.Path, item.Content)))));
    }

    private static GenerationResult RunPortable(params (string Path, string Content)[] inputs)
    {
        var engine = new DeterministicGenerationEngine<SemanticIrModel>(new SemanticIrFrontend(), new CSharpPortableBackend());
        return engine.Generate(new GenerationRequest(new DefinitionBatch(inputs.Select(static item => new DefinitionInput(item.Path, item.Content)))));
    }

    private static CSharpCompilation EmptyCompilation() => CSharpCompilation.Create(
        "CompositeDriverProbe",
        references: PlatformReferences(),
        options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

    private static IEnumerable<MetadataReference> PlatformReferences() => ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
        .Split(Path.PathSeparator)
        .Select(static path => MetadataReference.CreateFromFile(path));

    private static void CompileAndInvoke(IReadOnlyList<string> generated, params string[] sourcesAndType)
    {
        var typeName = sourcesAndType[^1];
        var sources = generated.Concat(sourcesAndType.Take(sourcesAndType.Length - 1));
        var compilation = CSharpCompilation.Create(
            "CompositeFixture_" + Guid.NewGuid().ToString("N"),
            sources.Select(static source => CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest))),
            PlatformReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, optimizationLevel: OptimizationLevel.Release));
        using var stream = new MemoryStream();
        var emit = compilation.Emit(stream);
        emit.Success.ShouldBeTrue(string.Join(Environment.NewLine, emit.Diagnostics));
        emit.Diagnostics.Where(static item => item.Severity == DiagnosticSeverity.Warning).ShouldBeEmpty();
        var assembly = Assembly.Load(stream.ToArray());
        assembly.GetType(typeName, throwOnError: true)!.GetMethod("Run", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null);
    }

    private sealed class InMemoryAdditionalText(string path, string content) : AdditionalText
    {
        public override string Path { get; } = path;
        public override SourceText GetText(CancellationToken cancellationToken = default) => SourceText.From(content);
    }
}
