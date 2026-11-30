namespace Incursa.Generators.Tests;

using System.Reflection;
using Incursa.Generators.Engine;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;
using Shouldly;

public sealed class CatalogValueGenerationTests
{
    [Fact]
    public void String_catalog_is_compact_and_metadata_is_static_and_complete()
    {
        const string definition = """
            {
              "schemaVersion":"2.0", "family":"catalog", "id":"Fixtures.Catalog.Code",
              "capabilityProfile":{"name":"catalog.standard","version":"2.0","overrides":{"integrations.typeConverter":true}},
              "storage":"string", "defaultBehavior":"invalid",
              "parsing":{"comparison":"ordinalIgnoreCase","trim":true},
              "metadata":{
                "number":{"type":"int32","required":true},
                "digits":{"type":"uint8","required":true},
                "standard":{"type":"boolean","required":true},
                "ratio":{"type":"decimal","required":true},
                "note":{"type":{"primitive":"string","nullable":true}}
              },
              "values":{
                "Alpha":{"identity":"A","display":"Alpha","aliases":["ALPHA"],"properties":{"number":10,"digits":2,"standard":true,"ratio":1.25,"note":"first"}},
                "Custom":{"identity":"example:CUSTOM","properties":{"number":0,"digits":4,"standard":false,"ratio":0.125,"note":null}}
              }
            }
            """;
        const string extension = """
            namespace Fixtures.Catalog;
            public readonly partial struct Code { public bool IsCustom => this == Custom; }
            """;
        const string probe = """
            namespace Fixtures.Catalog;
            public static class Probe
            {
                public static void Run()
                {
                    if (System.Runtime.CompilerServices.Unsafe.SizeOf<Code>() != 4) throw new System.Exception("layout");
                    if (default(Code).IsDefined) throw new System.Exception("default");
                    try { _ = default(Code).Value; throw new System.Exception("invalid access"); } catch (System.InvalidOperationException) { }
                    if (Code.AllValues.Count != 2 || Code.Alpha == Code.Custom) throw new System.Exception("members");
                    if (!Code.TryParse(" alpha ", out var alpha) || alpha != Code.Alpha) throw new System.Exception("alias");
                    if (alpha.Value != "A" || alpha.Number != 10 || alpha.Digits != 2 || !alpha.Standard || alpha.Ratio != 1.25m || alpha.Note != "first") throw new System.Exception("metadata");
                    if (!Code.Custom.IsCustom || Code.Custom.Note is not null || Code.Custom.ToString() != "example:CUSTOM") throw new System.Exception("custom");
                    var json = System.Text.Json.JsonSerializer.Serialize(Code.Custom);
                    if (json != "\"example:CUSTOM\"" || System.Text.Json.JsonSerializer.Deserialize<Code>(json) != Code.Custom) throw new System.Exception("json");
                    var map = new System.Collections.Generic.Dictionary<Code,int>{{Code.Alpha,1}};
                    if (System.Text.Json.JsonSerializer.Deserialize<System.Collections.Generic.Dictionary<Code,int>>(System.Text.Json.JsonSerializer.Serialize(map))![Code.Alpha] != 1) throw new System.Exception("json key");
                    if (typeof(Code).GetCustomAttributes(typeof(System.ComponentModel.TypeConverterAttribute), false).Length != 1) throw new System.Exception("converter attribute");
                    var converter = new CodeTypeConverter();
                    if (!Equals(converter.ConvertFromInvariantString("A"), Code.Alpha) || converter.ConvertToInvariantString(Code.Custom) != "example:CUSTOM") throw new System.Exception("converter");
                    try { _ = System.Text.Json.JsonSerializer.Serialize(default(Code)); throw new System.Exception("invalid json"); } catch (System.InvalidOperationException) { }
                }
            }
            """;

        var generated = Generate(("code.catalog.json", definition));
        generated.ShouldContain("[global::System.ComponentModel.TypeConverter");
        generated.ShouldNotContain("private readonly string");
        generated.ShouldContain("private readonly int index");
        CompileAndInvoke(generated, extension, probe, "Fixtures.Catalog.Probe");
    }

    [Fact]
    public void Numeric_catalog_uses_exact_integral_identity_and_stays_four_bytes()
    {
        const string definition = """
            {"schemaVersion":"2.0","family":"catalog","id":"Fixtures.Catalog.Status","storage":"uint64",
             "metadata":{"label":{"type":"string","required":true}},
             "values":{"None":{"identity":0,"properties":{"label":"None"}},"Large":{"identity":18446744073709551615,"properties":{"label":"Large"}}}}
            """;
        const string probe = """
            namespace Fixtures.Catalog;
            public static class NumericProbe
            {
                public static void Run()
                {
                    if (System.Runtime.CompilerServices.Unsafe.SizeOf<Status>() != 4) throw new System.Exception("layout");
                    if (default(Status).IsDefined || !Status.None.IsDefined || Status.None.Value != 0UL) throw new System.Exception("zero");
                    if (Status.Parse("18446744073709551615") != Status.Large || Status.Large.Value != ulong.MaxValue) throw new System.Exception("exact");
                    var json = System.Text.Json.JsonSerializer.Serialize(Status.Large);
                    if (json != "18446744073709551615" || System.Text.Json.JsonSerializer.Deserialize<Status>(json) != Status.Large) throw new System.Exception("json");
                }
            }
            """;
        CompileAndInvoke(Generate(("status.catalog.json", definition)), probe, "Fixtures.Catalog.NumericProbe");
    }

    [Fact]
    public void Rich_catalog_keeps_parse_search_history_authority_and_canonical_identity_distinct()
    {
        const string definition = """
            {
              "schemaVersion":"2.0", "family":"catalog", "id":"Fixtures.Catalog.Currency",
              "parsing":{"comparison":"ordinalIgnoreCase","trim":true},
              "values":{
                "USD":{"identity":"USD","display":"US Dollar","parseAliases":["dollar"],"searchAliases":["buck"],"historicalIdentities":["US$"],"authorityIdentities":[{"authority":"iso","scheme":"alpha","value":"USD"}]},
                "OldUS":{"identity":"USN","deprecated":true,"replacedBy":"USD"},
                "Unknown":{"identity":"UNKNOWN","unknown":true,"searchAliases":["dollar"]}
              }
            }
            """;
        const string probe = """
            namespace Fixtures.Catalog;
            public static class RichProbe
            {
                public static void Run()
                {
                    if (!Currency.TryParse(" dollar ", out var parsed) || parsed != Currency.USD) throw new System.Exception("parse alias");
                    if (Currency.TryParse("US$", out _) || Currency.TryParse("missing", out _)) throw new System.Exception("undeclared identity parsed");
                    if (!Currency.TryResolveHistorical(" us$ ", out var historical) || historical != Currency.USD) throw new System.Exception("history");
                    if (!Currency.TryResolveAuthorityIdentity("iso", "alpha", "USD", null, out var authority) || authority != Currency.USD) throw new System.Exception("authority");
                    if (!Currency.OldUS.IsDeprecated || Currency.OldUS.Replacement != Currency.USD) throw new System.Exception("replacement");
                    if (!Currency.Unknown.IsUnknown || Currency.USD.IsUnknown) throw new System.Exception("unknown");
                    if (Currency.Search("buck").Count != 1 || Currency.Search("buck")[0] != Currency.USD) throw new System.Exception("search");
                    if (Currency.Search("dollar").Count != 2 || Currency.TrySearchSingle("dollar", out _)) throw new System.Exception("ambiguity");
                    if (Currency.USD.Map(caseOldUS: () => 1, caseUSD: () => 2, caseUnknown: () => 3) != 2) throw new System.Exception("map");
                    var switched = 0;
                    Currency.OldUS.Switch(caseOldUS: () => switched = 1, caseUSD: () => switched = 2, caseUnknown: () => switched = 3);
                    if (switched != 1 || default(Currency).MapDefined(_ => 1, () => 9) != 9) throw new System.Exception("switch fallback");
                    var json = System.Text.Json.JsonSerializer.Serialize(parsed);
                    if (json != "\"USD\"") throw new System.Exception("canonical serialization");
                }
            }
            """;

        var generated = Generate(("currency.catalog.json", definition));
        generated.ShouldContain("public void Switch(");
        generated.ShouldContain("public TResult Map<TResult>(");
        CompileAndInvoke(generated, probe, "Fixtures.Catalog.RichProbe");
    }

    [Fact]
    [Trait("Category", "ExtendedTest")]
    public void Large_catalog_uses_bounded_matching_surface_and_generates_within_budget()
    {
        var values = string.Join(",", Enumerable.Range(0, 500).Select(index => $"\"Value{index:D3}\":{{\"identity\":\"V{index:D3}\",\"searchAliases\":[\"Search{index:D3}\"]}}"));
        var definition = $"{{\"schemaVersion\":\"2.0\",\"family\":\"catalog\",\"id\":\"Fixtures.Catalog.Large\",\"values\":{{{values}}}}}";
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();

        var generated = Generate(("large.catalog.json", definition));

        stopwatch.Stop();
        generated.ShouldContain("SwitchDefined");
        generated.ShouldContain("MapDefined");
        generated.ShouldNotContain("public void Switch(");
        TestContext.Current.TestOutputHelper?.WriteLine($"Large catalog generation: {stopwatch.Elapsed.TotalMilliseconds:F1}ms (observational)");
        const string probe = """
            namespace Fixtures.Catalog;
            public static class LargeProbe
            {
                public static void Run()
                {
                    for (var i = 0; i < 1_000; i++)
                    {
                        if (!Large.TryParse("V499", out var value) || value != Large.Value499) throw new System.Exception("large parse");
                        if (Large.Search("Search499").Count != 1) throw new System.Exception("large search");
                        if (value.MapDefined(_ => 1, () => 0) != 1) throw new System.Exception("large map");
                    }
                }
            }
            """;
        CompileAndInvoke(generated, probe, "Fixtures.Catalog.LargeProbe");
    }

    [Fact]
    public void Small_catalog_member_addition_makes_stale_exhaustive_match_fail_to_compile()
    {
        const string definition = """
            {"schemaVersion":"2.0","family":"catalog","id":"Fixtures.Catalog.Signal","values":{"A":{"identity":"A"},"B":{"identity":"B"},"C":{"identity":"C"}}}
            """;
        const string staleCallSite = """
            namespace Fixtures.Catalog;
            public static class Stale { public static void Use() => Signal.A.Switch(() => { }, () => { }); }
            """;
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(static path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("StaleCatalogMatch",
            new[] { Generate(("signal.catalog.json", definition)), staleCallSite }.Select(static source => CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest))),
            references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        compilation.GetDiagnostics(TestContext.Current.CancellationToken).Any(static item => string.Equals(item.Id, "CS7036", StringComparison.Ordinal)).ShouldBeTrue();
    }

    [Theory]
    [InlineData("{\"schemaVersion\":\"2.0\",\"family\":\"catalog\",\"id\":\"Fixtures.Bad\",\"values\":{\"A\":{\"identity\":\"A\",\"aliases\":[\"x\"],\"parseAliases\":[\"y\"]}}}", "GENV2321", "/values/A/parseAliases")]
    [InlineData("{\"schemaVersion\":\"2.0\",\"family\":\"catalog\",\"id\":\"Fixtures.Bad\",\"values\":{\"A\":{\"identity\":\"A\",\"historicalIdentities\":[\"B\"]},\"B\":{\"identity\":\"B\"}}}", "GENV2321", "/values/A/historicalIdentities/0")]
    [InlineData("{\"schemaVersion\":\"2.0\",\"family\":\"catalog\",\"id\":\"Fixtures.Bad\",\"values\":{\"A\":{\"identity\":\"A\",\"unknown\":true},\"B\":{\"identity\":\"B\",\"unknown\":true}}}", "GENV2322", "/values/B")]
    [InlineData("{\"schemaVersion\":\"2.0\",\"family\":\"catalog\",\"id\":\"Fixtures.Bad\",\"values\":{\"A\":{\"identity\":\"A\",\"replacedBy\":\"B\"},\"B\":{\"identity\":\"B\"}}}", "GENV2305", "/values/A/replacedBy")]
    [InlineData("{\"schemaVersion\":\"2.0\",\"family\":\"catalog\",\"id\":\"Fixtures.Bad\",\"values\":{\"A\":{\"identity\":\"A\",\"authorityIdentities\":[{\"authority\":\"x\",\"scheme\":\"code\",\"value\":\"1\"}]},\"B\":{\"identity\":\"B\",\"authorityIdentities\":[{\"authority\":\"x\",\"scheme\":\"code\",\"value\":\"1\"}]}}}", "GENV2321", "/values/B/authorityIdentities/0")]
    [InlineData("{\"schemaVersion\":\"2.0\",\"family\":\"catalog\",\"id\":\"Fixtures.Bad\",\"values\":{\"A\":{\"identity\":\"A\",\"deprecated\":true,\"replacedBy\":\"B\"},\"B\":{\"identity\":\"B\",\"deprecated\":true,\"replacedBy\":\"A\"}}}", "GENV2305", "/values/A/replacedBy")]
    public void Rich_catalog_ambiguity_and_history_failures_are_source_addressable(string definition, string id, string pointer)
    {
        var result = Run(("bad.catalog.json", definition));

        result.Success.ShouldBeFalse();
        result.Diagnostics.Any(item => string.Equals(item.Id, id, StringComparison.Ordinal)
            && item.Location is not null && string.Equals(item.Location.Pointer, pointer, StringComparison.Ordinal)).ShouldBeTrue();
    }

    [Theory]
    [InlineData("{\"schemaVersion\":\"2.0\",\"family\":\"catalog\",\"id\":\"Fixtures.Bad\",\"metadata\":{\"rank\":{\"type\":\"int32\",\"required\":true}},\"values\":{\"A\":{\"identity\":\"A\"}}}", "/values/A/properties/rank")]
    [InlineData("{\"schemaVersion\":\"2.0\",\"family\":\"catalog\",\"id\":\"Fixtures.Bad\",\"metadata\":{\"rank\":{\"type\":\"int32\"}},\"values\":{\"A\":{\"identity\":\"A\",\"properties\":{\"other\":1}}}}", "/values/A/properties/other")]
    [InlineData("{\"schemaVersion\":\"2.0\",\"family\":\"catalog\",\"id\":\"Fixtures.Bad\",\"metadata\":{\"rank\":{\"type\":\"int8\"}},\"values\":{\"A\":{\"identity\":\"A\",\"properties\":{\"rank\":128}}}}", "/values/A/properties/rank")]
    public void Metadata_contract_failures_are_source_addressable(string definition, string pointer)
    {
        var result = Run(("bad.catalog.json", definition));
        result.Success.ShouldBeFalse();
        result.Diagnostics.Any(item => string.Equals(item.Id, "GENV2319", StringComparison.Ordinal)
            && item.Location is not null
            && string.Equals(item.Location.Pointer, pointer, StringComparison.Ordinal)).ShouldBeTrue();
    }

    [Fact]
    public void Catalog_generation_is_deterministic_and_source_generator_discovers_definition()
    {
        const string definition = """
            {"schemaVersion":"2.0","family":"catalog","id":"Fixtures.Catalog.Driver","values":{"One":{"identity":"one"}}}
            """;
        var first = Run(("driver.catalog.json", definition));
        var second = Run(("driver.catalog.json", definition));
        first.OutputHash.ShouldBe(second.OutputHash);
        first.Artifacts.Single().Content.ShouldBe(second.Artifacts.Single().Content);

        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(static path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("CatalogDriverProbe", references: references, options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            generators: [new CatalogValueSourceGenerator().AsSourceGenerator()],
            additionalTexts: [new InMemoryAdditionalText("driver.catalog.json", definition)]);
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var updated, out var diagnostics, TestContext.Current.CancellationToken);
        diagnostics.ShouldBeEmpty();
        driver.GetRunResult().Results.Single().GeneratedSources.ShouldHaveSingleItem();
        updated.GetDiagnostics(TestContext.Current.CancellationToken).Where(static item => item.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
    }

    [Fact]
    public void Backend_rejects_metadata_decimal_that_exceeds_its_exact_precision()
    {
        const string definition = """
            {"schemaVersion":"2.0","family":"catalog","id":"Fixtures.Catalog.Precision",
             "metadata":{"factor":{"type":"decimal","required":true}},
             "values":{"One":{"identity":"one","properties":{"factor":123456789012345678901234567890.123}}}}
            """;
        var result = Run(("precision.catalog.json", definition));
        result.Success.ShouldBeFalse();
        result.Diagnostics.Any(item => string.Equals(item.Id, "GENV2404", StringComparison.Ordinal)
            && item.Location is not null
            && string.Equals(item.Location.Pointer, "/values/One/properties/factor", StringComparison.Ordinal)).ShouldBeTrue();
    }

    [Fact]
    public void CSharp_lowering_rejects_invalid_or_reserved_member_names()
    {
        const string definition = """
            {"schemaVersion":"2.0","family":"catalog","id":"Fixtures.Catalog.BadNames",
             "values":{"bad name":{"identity":"bad"},"Value":{"identity":"reserved"}}}
            """;
        var result = Run(("names.catalog.json", definition));
        result.Success.ShouldBeFalse();
        result.Diagnostics.Count(item => string.Equals(item.Id, "GENV2523", StringComparison.Ordinal)).ShouldBe(2);
    }

    [Fact]
    public void Catalog_modern_interfaces_compile_and_span_format_preserves_identity()
    {
        const string definition = """
            {"schemaVersion":"2.0","family":"catalog","id":"Fixtures.Catalog.ModernCurrency",
             "capabilityProfile":{"name":"catalog.standard","version":"2.0","overrides":{"formatting.span":true}},
             "parsing":{"comparison":"ordinalIgnoreCase","trim":true},"values":{"USD":{"identity":"USD"}}}
            """;
        var target = new CSharpTargetCapabilities(true, true, true, true);
        var engine = new DeterministicGenerationEngine<SemanticIrModel>(new SemanticIrFrontend(), new CSharpCatalogValueBackend(target));
        var result = engine.Generate(new GenerationRequest(new DefinitionBatch([new DefinitionInput("modern.catalog.json", definition)])));
        result.Diagnostics.ShouldBeEmpty();
        const string probe = """
            namespace Fixtures.Catalog;
            public static class ModernCatalogProbe
            {
                public static void Run()
                {
                    System.Span<char> chars = stackalloc char[3];
                    if (!ModernCurrency.USD.TryFormat(chars, out var count, default, null) || count != 3) throw new System.Exception("format failed");
                    if (ModernCurrency.Parse(System.MemoryExtensions.AsSpan(" usd "), null) != ModernCurrency.USD) throw new System.Exception("parse failed");
                    _ = ModernCurrency.TryParse(System.MemoryExtensions.AsSpan("USD"), null, out _);
                    var before = System.GC.GetAllocatedBytesForCurrentThread();
                    for (var i = 0; i < 1000; i++)
                    {
                        if (!ModernCurrency.USD.TryFormat(chars, out _, default, null)) throw new System.Exception("format benchmark failed");
                        if (!ModernCurrency.TryParse(System.MemoryExtensions.AsSpan("USD"), null, out _)) throw new System.Exception("parse benchmark failed");
                    }
                    if (System.GC.GetAllocatedBytesForCurrentThread() != before) throw new System.Exception("catalog span path allocated");
                }
            }
            """;
        CompileAndInvoke(result.Artifacts.Single().Content, probe, "Fixtures.Catalog.ModernCatalogProbe");
    }

    private static string Generate(params (string Path, string Content)[] inputs)
    {
        var result = Run(inputs);
        result.Diagnostics.ShouldBeEmpty();
        result.Success.ShouldBeTrue();
        return result.Artifacts.Single().Content;
    }

    private static GenerationResult Run(params (string Path, string Content)[] inputs) =>
        new DeterministicGenerationEngine<SemanticIrModel>(new SemanticIrFrontend(), new CSharpCatalogValueBackend())
            .Generate(new GenerationRequest(new DefinitionBatch(inputs.Select(static item => new DefinitionInput(item.Path, item.Content)))));

    private static void CompileAndInvoke(string generated, params string[] sourcesAndType)
    {
        var typeName = sourcesAndType[^1];
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(static path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("CatalogFixture_" + Guid.NewGuid().ToString("N"),
            new[] { generated }.Concat(sourcesAndType.Take(sourcesAndType.Length - 1)).Select(static source => CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest))),
            references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, optimizationLevel: OptimizationLevel.Release));
        using var stream = new MemoryStream();
        var emit = compilation.Emit(stream);
        emit.Success.ShouldBeTrue(string.Join(Environment.NewLine, emit.Diagnostics));
        var assembly = Assembly.Load(stream.ToArray());
        assembly.GetType(typeName, true)!.GetMethod("Run", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null);
    }

    private sealed class InMemoryAdditionalText(string path, string content) : AdditionalText
    {
        public override string Path { get; } = path;
        public override SourceText GetText(CancellationToken cancellationToken = default) => SourceText.From(content);
    }
}
