namespace Incursa.Generators.Tests;

using System.Reflection;
using Incursa.Generators.Engine;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;
using Shouldly;

public sealed class AtomicValueGenerationTests
{
    [Fact]
    public void String_atomic_value_normalizes_validates_serializes_and_supports_partial_extensions()
    {
        const string definition = """
            {
              "schemaVersion":"2.0",
              "family":"atomic",
              "id":"Fixtures.Atomic.CustomerCode",
              "storage":"string",
              "defaultBehavior":"invalid",
              "normalization":["trim","upperInvariant"],
              "validation":{"minLength":2,"maxLength":5,"pattern":"^[A-Z]+$"}
            }
            """;
        const string extension = """
            namespace Fixtures.Atomic;
            public readonly partial struct CustomerCode
            {
                public bool IsSpecial => this.Value == "VIP";
            }
            """;
        const string probe = """
            namespace Fixtures.Atomic;
            public static class AtomicProbe
            {
                public static void Run()
                {
                    if (default(CustomerCode).IsDefined) throw new System.Exception("default must be invalid");
                    try { _ = default(CustomerCode).Value; throw new System.Exception("undefined Value did not fail"); }
                    catch (System.InvalidOperationException) { }
                    try { _ = System.Text.Json.JsonSerializer.Serialize(default(CustomerCode)); throw new System.Exception("undefined JSON did not fail"); }
                    catch (System.InvalidOperationException) { }
                    var value = CustomerCode.Create(" vip ");
                    if (value.Value != "VIP" || value.ToString() != "VIP" || !value.IsSpecial) throw new System.Exception("normalization failed");
                    if (CustomerCode.TryCreate("1", out _)) throw new System.Exception("validation failed");
                    if (CustomerCode.Parse(" ab ") != CustomerCode.Create("AB")) throw new System.Exception("parse failed");
                    var json = System.Text.Json.JsonSerializer.Serialize(value);
                    if (json != "\"VIP\"") throw new System.Exception("scalar JSON failed");
                    var map = new System.Collections.Generic.Dictionary<CustomerCode, int> { [value] = 3 };
                    var mapJson = System.Text.Json.JsonSerializer.Serialize(map);
                    var roundTrip = System.Text.Json.JsonSerializer.Deserialize<System.Collections.Generic.Dictionary<CustomerCode, int>>(mapJson)!;
                    if (roundTrip[value] != 3) throw new System.Exception("property-name JSON failed");
                }
            }
            """;

        CompileAndInvoke(Generate(("customer.atomic.json", definition)), extension, probe, "Fixtures.Atomic.AtomicProbe");
    }

    [Fact]
    public void Numeric_defaults_are_explicit_and_storage_default_layout_stays_compact()
    {
        const string storageDefault = """
            {"schemaVersion":"2.0","family":"atomic","id":"Fixtures.Atomic.StorageInt","storage":"int32","defaultBehavior":"storageDefault"}
            """;
        const string invalidDefault = """
            {"schemaVersion":"2.0","family":"atomic","id":"Fixtures.Atomic.InvalidInt","storage":"int32","defaultBehavior":"invalid","validation":{"minimum":{"kind":"integer","value":"-10"},"maximum":{"kind":"integer","value":"10"}}}
            """;
        const string explicitDefault = """
            {"schemaVersion":"2.0","family":"atomic","id":"Fixtures.Atomic.ExplicitInt","storage":"int32","defaultBehavior":"explicit","defaultValue":"7"}
            """;
        const string probe = """
            namespace Fixtures.Atomic;
            public static class AtomicLayoutProbe
            {
                public static void Run()
                {
                    if (System.Runtime.CompilerServices.Unsafe.SizeOf<StorageInt>() != 4) throw new System.Exception("storage-default layout regressed");
                    if (!default(StorageInt).IsDefined || default(StorageInt).Value != 0) throw new System.Exception("storage default failed");
                    if (default(InvalidInt).IsDefined) throw new System.Exception("invalid default failed");
                    var zero = InvalidInt.Create(0);
                    if (!zero.IsDefined || zero.Value != 0 || zero == default) throw new System.Exception("valid zero aliased invalid default");
                    if (InvalidInt.TryCreate(11, out _)) throw new System.Exception("numeric maximum failed");
                    if (!default(ExplicitInt).IsDefined || default(ExplicitInt).Value != 7) throw new System.Exception("explicit default failed");
                    if (ExplicitInt.Create(0).Value != 0) throw new System.Exception("explicit default aliased storage zero");
                }
            }
            """;

        CompileAndInvoke(Generate(
            ("storage.atomic.json", storageDefault),
            ("invalid.atomic.json", invalidDefault),
            ("explicit.atomic.json", explicitDefault)), probe, "Fixtures.Atomic.AtomicLayoutProbe");
    }

    [Theory]
    [InlineData("boolean", "true")]
    [InlineData("int8", "-8")]
    [InlineData("int16", "-16")]
    [InlineData("int32", "-32")]
    [InlineData("int64", "-64")]
    [InlineData("uint8", "8")]
    [InlineData("uint16", "16")]
    [InlineData("uint32", "32")]
    [InlineData("uint64", "64")]
    [InlineData("guid", "12345678-1234-1234-1234-123456789abc")]
    [InlineData("date", "2026-11-30")]
    [InlineData("time", "12:34:56.0000000")]
    [InlineData("dateTime", "2026-11-30T12:34:56.0000000+00:00")]
    [InlineData("duration", "01:02:03")]
    [InlineData("decimal", "123.45")]
    [InlineData("bigInteger", "123456789012345678901234567890")]
    public void Supported_primitive_round_trips_canonical_text_and_json(string storage, string canonical)
    {
        var definition = $$"""
            {"schemaVersion":"2.0","family":"atomic","id":"Fixtures.Atomic.PrimitiveValue","storage":"{{storage}}","defaultBehavior":"invalid"}
            """;
        var probe = $$"""
            namespace Fixtures.Atomic;
            public static class PrimitiveProbe
            {
                public static void Run()
                {
                    var value = PrimitiveValue.Parse("{{canonical}}");
                    if (value.ToString() != "{{canonical}}") throw new System.Exception("canonical format failed: " + value);
                    var json = System.Text.Json.JsonSerializer.Serialize(value);
                    var roundTrip = System.Text.Json.JsonSerializer.Deserialize<PrimitiveValue>(json);
                    if (roundTrip != value) throw new System.Exception("JSON round trip failed: " + json);
                }
            }
            """;
        CompileAndInvoke(Generate(("primitive.atomic.json", definition)), probe, "Fixtures.Atomic.PrimitiveProbe");
    }

    [Fact]
    public void Atomic_generation_is_deterministic_and_reports_bounded_lowering_diagnostics()
    {
        const string valid = """
            {"schemaVersion":"2.0","family":"atomic","id":"Fixtures.Atomic.Code","storage":"string","validation":{"pattern":"^[A-Z]+$"}}
            """;
        var first = Run(("code.atomic.json", valid));
        var second = Run(("code.atomic.json", valid));
        first.OutputHash.ShouldBe(second.OutputHash);
        first.Artifacts.Single().Content.ShouldBe(second.Artifacts.Single().Content);

        const string invalidPattern = """
            {"schemaVersion":"2.0","family":"atomic","id":"Fixtures.Atomic.Bad","storage":"string","validation":{"pattern":"["}}
            """;
        var invalid = Run(("bad.atomic.json", invalidPattern));
        invalid.Success.ShouldBeFalse();
        invalid.Diagnostics.Any(item => string.Equals(item.Id, "GENV2504", StringComparison.Ordinal)
            && item.Location is not null
            && string.Equals(item.Location.Pointer, "/validation/pattern", StringComparison.Ordinal)).ShouldBeTrue();

        const string collisionA = """
            {"schemaVersion":"2.0","family":"atomic","id":"Fixtures.Atomic.A-B","storage":"int32"}
            """;
        const string collisionB = """
            {"schemaVersion":"2.0","family":"atomic","id":"Fixtures.Atomic.A_B","storage":"int32"}
            """;
        var collision = Run(("a.atomic.json", collisionA), ("b.atomic.json", collisionB));
        collision.Diagnostics.ShouldContain(item => item.Id == "GENV2501");
        collision.Artifacts.ShouldBeEmpty();
    }

    [Fact]
    public void Atomic_defaults_and_backend_capabilities_fail_with_source_addressable_diagnostics()
    {
        const string missingExplicitDefault = """
            {"schemaVersion":"2.0","family":"atomic","id":"Fixtures.Atomic.Missing","storage":"int32","defaultBehavior":"explicit"}
            """;
        var missing = Run(("missing.atomic.json", missingExplicitDefault));
        missing.Diagnostics.Any(item => string.Equals(item.Id, "GENV2302", StringComparison.Ordinal) && item.Location is not null && string.Equals(item.Location.Pointer, "/defaultValue", StringComparison.Ordinal)).ShouldBeTrue();
        missing.Artifacts.ShouldBeEmpty();

        const string invalidStringStorageDefault = """
            {"schemaVersion":"2.0","family":"atomic","id":"Fixtures.Atomic.Text","storage":"string","defaultBehavior":"storageDefault"}
            """;
        var storageDefault = Run(("text.atomic.json", invalidStringStorageDefault));
        storageDefault.Diagnostics.Any(item => string.Equals(item.Id, "GENV2502", StringComparison.Ordinal) && item.Location is not null && string.Equals(item.Location.Pointer, "/defaultBehavior", StringComparison.Ordinal)).ShouldBeTrue();
        storageDefault.Artifacts.ShouldBeEmpty();

        const string rational = """
            {"schemaVersion":"2.0","family":"atomic","id":"Fixtures.Atomic.Ratio","storage":"rational","defaultBehavior":"invalid"}
            """;
        var unsupportedPrimitive = Run(("ratio.atomic.json", rational));
        unsupportedPrimitive.Diagnostics.Any(item => string.Equals(item.Id, "GENV2402", StringComparison.Ordinal) && item.Location is not null && string.Equals(item.Location.Pointer, "/storage", StringComparison.Ordinal)).ShouldBeTrue();
        unsupportedPrimitive.Artifacts.ShouldBeEmpty();

        const string arithmetic = """
            {
              "schemaVersion":"2.0",
              "family":"atomic",
              "id":"Fixtures.Atomic.Amount",
              "storage":"decimal",
              "capabilityProfile":{
                "name":"atomic.standard",
                "version":"2.0",
                "overrides":{"operators.arithmetic":true}
              }
            }
            """;
        var unsupportedCapability = Run(("amount.atomic.json", arithmetic));
        unsupportedCapability.Diagnostics.ShouldContain(item => item.Id == "GENV2403");
        unsupportedCapability.Artifacts.ShouldBeEmpty();
    }

    [Fact]
    public void Atomic_source_generator_discovers_atomic_json_and_emits_compilable_source()
    {
        const string definition = """
            {"schemaVersion":"2.0","family":"atomic","id":"Fixtures.Atomic.DriverCode","storage":"string","defaultBehavior":"invalid"}
            """;
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(static path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create(
            "AtomicDriverProbe",
            references: references,
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            generators: [new AtomicValueSourceGenerator().AsSourceGenerator()],
            additionalTexts: [new InMemoryAdditionalText("driver.atomic.json", definition)]);

        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var updated, out var diagnostics, TestContext.Current.CancellationToken);

        diagnostics.ShouldBeEmpty();
        driver.GetRunResult().Results.Single().GeneratedSources.ShouldHaveSingleItem();
        updated.GetDiagnostics(TestContext.Current.CancellationToken).Where(static item => item.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
    }

    [Fact]
    public void Modern_formatting_is_opt_in_and_target_aware()
    {
        const string definition = """
            {
              "schemaVersion":"2.0","family":"atomic","id":"Fixtures.Atomic.ModernCode","storage":"string","defaultBehavior":"invalid",
              "capabilityProfile":{"name":"atomic.standard","version":"2.0","overrides":{"formatting.span":true}}
            }
            """;
        var target = new CSharpTargetCapabilities(spanFormatting: true, spanParsing: true, utf8Formatting: true, utf8Parsing: true);
        var engine = new DeterministicGenerationEngine<SemanticIrModel>(new SemanticIrFrontend(), new CSharpAtomicValueBackend(target));
        var result = engine.Generate(new GenerationRequest(new DefinitionBatch([new DefinitionInput("modern.atomic.json", definition)])));
        result.Diagnostics.ShouldBeEmpty();
        var generated = result.Artifacts.Single().Content;
        generated.ShouldContain("global::System.ISpanFormattable");
        generated.ShouldContain("global::System.ISpanParsable<ModernCode>");
        generated.ShouldContain("global::System.IUtf8SpanFormattable");
        generated.ShouldContain("global::System.IUtf8SpanParsable<ModernCode>");
        const string probe = """
            namespace Fixtures.Atomic;
            public static class ModernProbe
            {
                public static void Run()
                {
                    var value = ModernCode.Parse("ABC");
                    System.Span<char> chars = stackalloc char[3];
                    if (!value.TryFormat(chars, out var written, default, null) || written != 3 || !System.MemoryExtensions.SequenceEqual(chars, System.MemoryExtensions.AsSpan("ABC"))) throw new System.Exception("span format failed");
                    if (ModernCode.Parse(System.MemoryExtensions.AsSpan("ABC"), null) != value) throw new System.Exception("span parse failed");
                    System.Span<byte> bytes = stackalloc byte[3];
                    if (!value.TryFormat(bytes, out var byteCount, default, null) || byteCount != 3) throw new System.Exception("utf8 format failed");
                    if (ModernCode.Parse(bytes, null) != value) throw new System.Exception("utf8 parse failed");
                }
            }
            """;
        CompileAndInvoke([generated], probe, "Fixtures.Atomic.ModernProbe");

        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(static path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("ModernDriverProbe", references: references, options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            generators: [new AtomicValueSourceGenerator().AsSourceGenerator()],
            additionalTexts: [new InMemoryAdditionalText("modern.atomic.json", definition)]);
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var updated, out var diagnostics, TestContext.Current.CancellationToken);
        diagnostics.ShouldBeEmpty();
        driver.GetRunResult().Results.Single().GeneratedSources.Single().SourceText.ToString().ShouldContain("global::System.ISpanFormattable");
        updated.GetDiagnostics(TestContext.Current.CancellationToken).Where(static item => item.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();

        var portable = Run(("modern.atomic.json", definition));
        portable.Success.ShouldBeFalse();
        portable.Diagnostics.ShouldContain(item => item.Id == "GENV2403" && item.Message.Contains("value.formatting.span", StringComparison.Ordinal));
    }

    private static IReadOnlyList<string> Generate(params (string Path, string Content)[] inputs)
    {
        var result = Run(inputs);
        result.Diagnostics.ShouldBeEmpty();
        result.Success.ShouldBeTrue();
        return result.Artifacts.Select(static item => item.Content).ToArray();
    }

    private static GenerationResult Run(params (string Path, string Content)[] inputs)
    {
        var engine = new DeterministicGenerationEngine<SemanticIrModel>(new SemanticIrFrontend(), new CSharpAtomicValueBackend());
        return engine.Generate(new GenerationRequest(new DefinitionBatch(inputs.Select(static item => new DefinitionInput(item.Path, item.Content)))));
    }

    private static void CompileAndInvoke(IReadOnlyList<string> generated, params string[] sourcesAndType)
    {
        var typeName = sourcesAndType[^1];
        var sources = generated.Concat(sourcesAndType.Take(sourcesAndType.Length - 1));
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(static path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create(
            "AtomicFixture_" + Guid.NewGuid().ToString("N"),
            sources.Select(static source => CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest))),
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, optimizationLevel: OptimizationLevel.Release));
        using var stream = new MemoryStream();
        var emit = compilation.Emit(stream);
        emit.Success.ShouldBeTrue(string.Join(Environment.NewLine, emit.Diagnostics));
        var assembly = Assembly.Load(stream.ToArray());
        assembly.GetType(typeName, throwOnError: true)!.GetMethod("Run", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null);
    }

    private sealed class InMemoryAdditionalText(string path, string content) : AdditionalText
    {
        public override string Path { get; } = path;

        public override SourceText GetText(CancellationToken cancellationToken = default) => SourceText.From(content);
    }
}
