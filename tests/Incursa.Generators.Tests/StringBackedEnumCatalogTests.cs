namespace Incursa.Generators.Tests;

using System.Collections.Immutable;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.Loader;
using System.Text;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;
using Shouldly;

#pragma warning disable MA0051 // End-to-end probes intentionally keep each behavioral contract in one test.

public class StringBackedEnumCatalogTests
{
    [Fact]
    [Trait("Category", "Smoke")]
    public void CurrencyCatalogCompilesAndRunsWithOnlyBclReferences()
    {
        var sources = GenerateCurrencyFixture();
        sources.ShouldAllBe(source => !source.source.Contains("CommunityToolkit", StringComparison.Ordinal));

        const string probe = """
            namespace Incursa.Generators.Tests.Fixtures;

            using System;
            using System.Linq;
            using System.Runtime.CompilerServices;
            using System.Text.Json;

            public readonly partial record struct GeneratedCurrencyCode
            {
                public bool IsCustom => !IsStandard;
            }

            public static class CurrencyCatalogProbe
            {
                public static string Run()
                {
                    if (Unsafe.SizeOf<GeneratedCurrencyCode>() != 4)
                    {
                        throw new InvalidOperationException("The generated value is not four bytes.");
                    }

                    var undefined = default(GeneratedCurrencyCode);
                    if (undefined.IsDefined || undefined == GeneratedCurrencyCode.None)
                    {
                        throw new InvalidOperationException("The invalid default aliases a declared member.");
                    }

                    ExpectInvalidOperation(() => _ = undefined.Value);
                    ExpectInvalidOperation(() => _ = undefined.DisplayName);
                    ExpectInvalidOperation(() => _ = undefined.NumericCode);

                    try
                    {
                        _ = JsonSerializer.Serialize(undefined);
                        throw new InvalidOperationException("Undefined JSON serialization succeeded.");
                    }
                    catch (JsonException)
                    {
                    }

                    if (GeneratedCurrencyCode.TryParse("missing", out var failed) || failed.IsDefined)
                    {
                        throw new InvalidOperationException("TryParse failure did not preserve the invalid sentinel.");
                    }

                    var converter = new GeneratedCurrencyCode.GeneratedCurrencyCodeTypeConverter();
                    if (!GeneratedCurrencyCode.USD.Equals(converter.ConvertFrom(" usd ")))
                    {
                        throw new InvalidOperationException("The TypeConverter did not use configured normalization.");
                    }

                    try
                    {
                        _ = converter.ConvertFrom("missing");
                        throw new InvalidOperationException("The TypeConverter accepted an undeclared value.");
                    }
                    catch (ArgumentOutOfRangeException)
                    {
                    }

                    if (GeneratedCurrencyCode.USD.Value != "USD" ||
                        GeneratedCurrencyCode.USD.NumericCode != 840 ||
                        GeneratedCurrencyCode.USD.MinorUnit != 2 ||
                        !GeneratedCurrencyCode.USD.IsStandard ||
                        GeneratedCurrencyCode.JPY.MinorUnit != 0 ||
                        GeneratedCurrencyCode.KWD.MinorUnit != 3 ||
                        GeneratedCurrencyCode.CLF.MinorUnit != 4 ||
                        GeneratedCurrencyCode.BRL.MinorUnit != 2)
                    {
                        throw new InvalidOperationException("Catalog metadata is incorrect.");
                    }

                    if (!GeneratedCurrencyCode.IncursaCredits.IsCustom ||
                        GeneratedCurrencyCode.IncursaCredits.Value != "incursa:CREDITS")
                    {
                        throw new InvalidOperationException("The checked-in custom value is incorrect.");
                    }

                    if (GeneratedCurrencyCode.AllValues.Count != 7 ||
                        GeneratedCurrencyCode.AllValues.Contains(undefined) ||
                        GeneratedCurrencyCode.AllValues.Distinct().Count() != GeneratedCurrencyCode.AllValues.Count)
                    {
                        throw new InvalidOperationException("AllValues contains an invalid or duplicate member.");
                    }

                    foreach (var value in GeneratedCurrencyCode.AllValues)
                    {
                        if (!value.IsDefined || GeneratedCurrencyCode.Parse($"  {value.Value.ToLowerInvariant()}  ") != value)
                        {
                            throw new InvalidOperationException($"Parse round-trip failed for {value.Value}.");
                        }

                        var json = JsonSerializer.Serialize(value);
                        if (JsonSerializer.Deserialize<GeneratedCurrencyCode>(json) != value || value.ToString() != value.Value)
                        {
                            throw new InvalidOperationException($"JSON or formatting round-trip failed for {value.Value}.");
                        }
                    }

                    return string.Join(",", GeneratedCurrencyCode.AllValues.Select(value => value.Value));
                }

                private static void ExpectInvalidOperation(Action action)
                {
                    try
                    {
                        action();
                    }
                    catch (InvalidOperationException)
                    {
                        return;
                    }

                    throw new InvalidOperationException("An invalid value was accessed without a deterministic failure.");
                }
            }
            """;

        var result = CompileAndInvoke(sources.Select(source => source.source).Append(probe), "Incursa.Generators.Tests.Fixtures.CurrencyCatalogProbe");
        result.ShouldBe("NONE,USD,JPY,KWD,CLF,BRL,incursa:CREDITS");
    }

    [Fact]
    [Trait("Category", "Smoke")]
    public void CatalogGenerationIsDeterministicAndKeepsMetadataStatic()
    {
        var first = GenerateCurrencyFixture();
        var second = GenerateCurrencyFixture();
        first.ShouldBe(second);

        var mainSource = first.Single(source => source.fileName.EndsWith(".g.cs", StringComparison.Ordinal) && !source.fileName.Contains(".Data.", StringComparison.Ordinal) && !source.fileName.Contains(".Converters.", StringComparison.Ordinal)).source;
        mainSource.ShouldContain("private readonly int index;");
        mainSource.ShouldContain("public int NumericCode => NumericCodeValues[GetDefinedArrayIndex()];");
        mainSource.ShouldNotContain("NumericCode { get; init; }");
        mainSource.ShouldNotContain("private readonly string");

        var dataSource = first.Single(source => source.fileName.Contains(".Data.", StringComparison.Ordinal)).source;
        dataSource.ShouldContain("private static readonly int[] NumericCodeValues");
        dataSource.ShouldContain("dictionary.Add(\"incursa:CREDITS\",");
    }

    [Fact]
    public void LegacyProfileRetainsDefaultAndParsingSemantics()
    {
        const string definition = """
            {
              "name": "LegacyStatus",
              "namespace": "LegacyFixture",
              "values": {
                "First": { "value": "first" },
                "Second": { "value": "second" }
              }
            }
            """;
        var sources = Generate("LegacyStatus.enum.json", definition);
        var combined = string.Join("\n", sources.Select(source => source.source));
        combined.ShouldNotContain("IsDefined");
        combined.ShouldNotContain("CommunityToolkit");

        const string probe = """
            namespace LegacyFixture;

            public static class LegacyProbe
            {
                public static string Run()
                {
                    if (default(LegacyStatus) != LegacyStatus.First || LegacyStatus.Parse("FIRST") != LegacyStatus.First)
                    {
                        throw new System.InvalidOperationException("Legacy default or comparer behavior changed.");
                    }

                    if (LegacyStatus.TryParse(" first ").HasValue || LegacyStatus.AllValues.Count != 2)
                    {
                        throw new System.InvalidOperationException("Legacy trim or collection behavior changed.");
                    }

                    return LegacyStatus.First.Value;
                }
            }
            """;

        CompileAndInvoke(sources.Select(source => source.source).Append(probe), "LegacyFixture.LegacyProbe").ShouldBe("first");
    }

    [Fact]
    public void LegacyGeneratorParametersPreserveThePublicTupleModel()
    {
        IReadOnlyList<(string Value, string Name, string? DisplayName, string? Documentation)> values =
            new[] { ("first", "First", (string?)"First value", (string?)"Legacy documentation") };
        IReadOnlyList<(string Type, string Name)> properties = new[] { ("int", "Rank") };

        var parameters = new StringBackedEnumTypeGenerator.GeneratorParams(
            "LegacyStatus",
            "LegacyFixture",
            true,
            values,
            properties,
            "LegacyStatus.enum.json");

        parameters.EnumValues.ShouldBeSameAs(values);
        parameters.AdditionalProperties.ShouldBeSameAs(properties);
        parameters.ValueDefinitions.Single().Value.ShouldBe("first");
        parameters.PropertyDefinitions.Single().Name.ShouldBe("Rank");
    }

    [Fact]
    public void OrdinalComparisonRejectsCaseVariants()
    {
        const string definition = """
            {
              "name": "StrictCode",
              "namespace": "StrictFixture",
              "defaultBehavior": "invalid",
              "stringComparison": "ordinal",
              "values": { "Upper": { "value": "UPPER" } }
            }
            """;
        var sources = Generate("StrictCode.enum.json", definition);
        const string probe = """
            namespace StrictFixture;

            public static class StrictProbe
            {
                public static string Run()
                {
                    if (StrictCode.TryParse("upper").HasValue || StrictCode.TryParse(" UPPER ").HasValue)
                    {
                        throw new System.InvalidOperationException("Ordinal or no-trim parsing changed.");
                    }

                    return StrictCode.Parse("UPPER").Value;
                }
            }
            """;

        CompileAndInvoke(sources.Select(source => source.source).Append(probe), "StrictFixture.StrictProbe").ShouldBe("UPPER");
    }

    [Fact]
    public void CatalogSupportsBoundedLiteralTypesAndNullableVariants()
    {
        const string definition = """
            {
              "name": "LiteralCatalog",
              "namespace": "LiteralFixture",
              "propertyStorage": "catalog",
              "properties": {
                "Text": { "type": "string", "required": true },
                "Flag": { "type": "bool", "required": true },
                "SByte": { "type": "sbyte", "required": true },
                "Byte": { "type": "byte", "required": true },
                "Short": { "type": "short", "required": true },
                "UShort": { "type": "ushort", "required": true },
                "Int": { "type": "int", "required": true },
                "UInt": { "type": "uint", "required": true },
                "Long": { "type": "long", "required": true },
                "ULong": { "type": "ulong", "required": true },
                "Amount": { "type": "decimal", "required": true },
                "OptionalAmount": { "type": "decimal?" },
                "OptionalText": { "type": "string?" }
              },
              "values": {
                "One": {
                  "value": "one",
                  "properties": {
                    "Text": "quoted \"text\"",
                    "Flag": true,
                    "SByte": -1,
                    "Byte": 255,
                    "Short": -2,
                    "UShort": 65535,
                    "Int": -3,
                    "UInt": 4294967295,
                    "Long": -4,
                    "ULong": 18446744073709551615,
                    "Amount": 12.345,
                    "OptionalAmount": null,
                    "OptionalText": null
                  }
                }
              }
            }
            """;
        var sources = Generate("LiteralCatalog.enum.json", definition);
        const string probe = """
            namespace LiteralFixture;

            public static class LiteralProbe
            {
                public static string Run()
                {
                    var value = LiteralCatalog.One;
                    if (value.Text != "quoted \"text\"" || !value.Flag || value.Byte != byte.MaxValue ||
                        value.UShort != ushort.MaxValue || value.UInt != uint.MaxValue || value.ULong != ulong.MaxValue ||
                        value.Amount != 12.345M || value.OptionalAmount != null || value.OptionalText != null)
                    {
                        throw new System.InvalidOperationException("A bounded catalog literal was emitted incorrectly.");
                    }

                    return value.Text;
                }
            }
            """;

        CompileAndInvoke(sources.Select(source => source.source).Append(probe), "LiteralFixture.LiteralProbe").ShouldBe("quoted \"text\"");
    }

    [Fact]
    public void XmlDefinitionsSupportCatalogMetadataAndInvalidDefault()
    {
        const string definition = """
            <StringEnum name="XmlCatalog" namespace="XmlFixture" defaultBehavior="invalid" propertyStorage="catalog" stringComparison="ordinalIgnoreCase" trimInput="true">
              <Property name="NumericCode" type="int" required="true" />
              <Value name="Usd" value="USD" display="US Dollar">
                <Property name="NumericCode" value="840" />
              </Value>
            </StringEnum>
            """;
        var parameters = StringBackedEnumTypeGenerator.GetParams(XElement.Parse(definition), null, "XmlCatalog.enum.xml")
            ?? throw new InvalidOperationException("The XML definition produced no generator parameters.");
        var sources = new[]
        {
            StringBackedEnumTypeGenerator.Generate(parameters, null),
            StringBackedEnumTypeGenerator.GenerateDataFile(parameters, null),
            StringBackedEnumTypeGenerator.GenerateConvertersFile(parameters, null),
        }.Select(source => source ?? throw new InvalidOperationException("The XML definition produced no source."));
        const string probe = """
            namespace XmlFixture;

            public static class XmlProbe
            {
                public static string Run()
                {
                    if (default(XmlCatalog).IsDefined || XmlCatalog.Parse(" usd ") != XmlCatalog.Usd || XmlCatalog.Usd.NumericCode != 840)
                    {
                        throw new System.InvalidOperationException("The XML catalog profile was not honored.");
                    }

                    return XmlCatalog.Usd.DisplayName;
                }
            }
            """;

        CompileAndInvoke(sources.Append(probe), "XmlFixture.XmlProbe").ShouldBe("US Dollar");
    }

    [Fact]
    public void CatalogEscapesCanonicalStringsAndDocumentation()
    {
        const string definition = """
            {
              "name": "EscapedCatalog",
              "namespace": "EscapedFixture",
              "defaultBehavior": "invalid",
              "values": {
                "Escaped": {
                  "value": "quote\"slash\\newline\n",
                  "display": "Display <&>",
                  "documentation": "Use <tag> & \"quotes\"."
                }
              }
            }
            """;
        var sources = Generate("EscapedCatalog.enum.json", definition);
        var combined = string.Join("\n", sources.Select(source => source.source));
        combined.ShouldContain("Use &lt;tag&gt; &amp; \"quotes\".");

        const string probe = """
            namespace EscapedFixture;

            public static class EscapedProbe
            {
                public static string Run() => EscapedCatalog.Parse("quote\"slash\\newline\n").Value;
            }
            """;

        CompileAndInvoke(sources.Select(source => source.source).Append(probe), "EscapedFixture.EscapedProbe")
            .ShouldBe("quote\"slash\\newline\n");
    }

    [Fact]
    public void LegacyValueAndNumberGeneratorsNoLongerEmitCommunityToolkitGuards()
    {
        var stringParameters = new StringBackedTypeGenerator.GeneratorParams(
            "LegacyText",
            "DependencyFixture",
            true,
            null,
            null,
            null,
            "LegacyText.string.json");
        var numberParameters = new NumberBackedEnumTypeGenerator.GeneratorParams(
            "LegacyNumber",
            "DependencyFixture",
            true,
            "int",
            new[] { ("1", "One", (string?)"One") },
            null,
            "LegacyNumber.number_enum.json");

        var stringSource = StringBackedTypeGenerator.Generate(stringParameters, null)
            ?? throw new InvalidOperationException("The string-backed generator returned no source.");
        var numberSource = NumberBackedEnumTypeGenerator.Generate(numberParameters, null)
            ?? throw new InvalidOperationException("The number-backed enum generator returned no source.");

        stringSource.ShouldNotContain("CommunityToolkit");
        numberSource.ShouldNotContain("CommunityToolkit");
        stringSource.ShouldContain("throw new ArgumentNullException(nameof(value));");
        numberSource.ShouldContain("throw new ArgumentNullException(nameof(s));");
    }

    [Theory]
    [InlineData("""
        { "name":"Bad", "namespace":"Fixture", "propertyStorage":"catalog", "properties":{"Code":{"type":"int","required":true}}, "values":{"A":{"value":"A","properties":{}}} }
        """, "Missing required property 'Code' on member 'A'")]
    [InlineData("""
        { "name":"Bad", "namespace":"Fixture", "propertyStorage":"catalog", "properties":{"Code":{"type":"int"}}, "values":{"A":{"value":"A","properties":{"Unknown":1}}} }
        """, "Unknown property 'Unknown' on member 'A'")]
    [InlineData("""
        { "name":"Bad", "namespace":"Fixture", "stringComparison":"ordinalIgnoreCase", "values":{"A":{"value":"same"},"B":{"value":"SAME"}} }
        """, "Duplicate serialized value 'SAME'")]
    [InlineData("""
        { "name":"Bad", "namespace":"Fixture", "propertyStorage":"catalog", "properties":{"Code":{"type":"int"}}, "values":{"A":{"value":"A","properties":{"Code":"not-an-int"}}} }
        """, "member 'A', property 'Code'")]
    [InlineData("""
        { "name":"Bad", "namespace":"Fixture", "propertyStorage":"catalog", "properties":{"When":{"type":"DateTime"}}, "values":{"A":{"value":"A"}} }
        """, "Unsupported metadata type 'DateTime'")]
    [InlineData("""
        { "name":"Bad", "namespace":"Fixture", "values":{"not-valid!":{"value":"A"}} }
        """, "Invalid member identifier 'not-valid!'")]
    [InlineData("""
        { "name":"Bad", "namespace":"Fixture", "values":{"A":{"value":"A"},"A":{"value":"B"}} }
        """, "Duplicate member name 'A'")]
    [InlineData("{", "Malformed JSON")]
    public void InvalidDefinitionsIdentifyTheSourceAndMemberOrProperty(string definition, string expectedMessage)
    {
        var exception = Should.Throw<InvalidDataException>(() => Generate("BrokenCatalog.enum.json", definition));
        exception.Message.ShouldContain(expectedMessage);
        exception.Message.ShouldContain("BrokenCatalog.enum.json");
    }

    [Fact]
    public void InvalidDefinitionProducesAFileScopedGeneratorDiagnostic()
    {
        const string definition = """
            {
              "name": "Broken",
              "namespace": "Fixture",
              "propertyStorage": "catalog",
              "properties": { "Code": { "type": "int", "required": true } },
              "values": { "A": { "value": "A", "properties": {} } }
            }
            """;
        var compilation = CSharpCompilation.Create(
            "DiagnosticInput",
            references: BclReferences,
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var generator = new StringBackedEnumTypeSourceGenerator();
        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            generators: new[] { generator.AsSourceGenerator() },
            additionalTexts: ImmutableArray.Create<AdditionalText>(new InMemoryAdditionalText("Definitions/Broken.enum.json", definition)),
            parseOptions: CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Latest));

        driver = driver.RunGenerators(compilation, TestContext.Current.CancellationToken);
        var diagnostic = driver.GetRunResult().Diagnostics.Single(d => string.Equals(d.Id, "BG004", StringComparison.Ordinal));
        diagnostic.GetMessage().ShouldContain("Definitions/Broken.enum.json");
        diagnostic.GetMessage().ShouldContain("member 'A'");
        diagnostic.GetMessage().ShouldContain("property 'Code'");
    }

    [Fact]
    [Trait("Category", "ExtendedTest")]
    public void LargeMetadataCatalogGenerationAndCompilationRemainsBounded()
    {
        var definition = new StringBuilder("""
            {"name":"LargeCatalog","namespace":"LargeFixture","defaultBehavior":"invalid","propertyStorage":"catalog","properties":{"Code":{"type":"int","required":true},"Enabled":{"type":"bool","required":true}},"values":{
            """);
        for (var i = 0; i < 1_000; i++)
        {
            if (i > 0)
            {
                definition.Append(',');
            }

            definition.Append('"').Append("Value").Append(i).Append("\":{\"value\":\"VALUE-").Append(i)
                .Append("\",\"properties\":{\"Code\":").Append(i).Append(",\"Enabled\":true}}");
        }

        definition.Append("}}");
        var stopwatch = Stopwatch.StartNew();
        var sources = Generate("LargeCatalog.enum.json", definition.ToString());
        var compilation = CreateCompilation(sources.Select(source => source.source), "LargeCatalogAssembly");
        using var peStream = new MemoryStream();
        var emitResult = compilation.Emit(peStream, cancellationToken: TestContext.Current.CancellationToken);
        stopwatch.Stop();

        emitResult.Success.ShouldBeTrue(string.Join(Environment.NewLine, emitResult.Diagnostics));
        TestContext.Current.TestOutputHelper?.WriteLine($"Legacy metadata catalog generation and compilation: {stopwatch.Elapsed.TotalMilliseconds:F1}ms (observational)");
    }

    private static IReadOnlyList<(string fileName, string source)> GenerateCurrencyFixture()
    {
        var fixturePath = Path.Combine(AppContext.BaseDirectory, "GeneratedCurrencyCode.enum.json");
        return Generate(fixturePath, File.ReadAllText(fixturePath));
    }

    private static IReadOnlyList<(string fileName, string source)> Generate(string filePath, string definition)
    {
        var generator = new StringBackedEnumTypeSourceGenerator();
        return generator.GenerateFromFiles(filePath, definition, TestContext.Current.CancellationToken)?.ToList()
            ?? throw new InvalidOperationException("The generator returned no sources.");
    }

    private static string CompileAndInvoke(IEnumerable<string> sources, string probeType)
    {
        var compilation = CreateCompilation(sources, "GeneratedCatalog_" + Guid.NewGuid().ToString("N"));
        using var peStream = new MemoryStream();
        var emitResult = compilation.Emit(peStream, cancellationToken: TestContext.Current.CancellationToken);
        emitResult.Success.ShouldBeTrue(string.Join(Environment.NewLine, emitResult.Diagnostics));
        peStream.Position = 0;

        var loadContext = new AssemblyLoadContext(compilation.AssemblyName!, isCollectible: true);
        try
        {
            var assembly = loadContext.LoadFromStream(peStream);
            var method = assembly.GetType(probeType, throwOnError: true)!.GetMethod("Run", BindingFlags.Public | BindingFlags.Static)!;
            return (string)method.Invoke(null, null)!;
        }
        catch (TargetInvocationException ex) when (ex.InnerException != null)
        {
            throw ex.InnerException;
        }
        finally
        {
            loadContext.Unload();
        }
    }

    private static CSharpCompilation CreateCompilation(IEnumerable<string> sources, string assemblyName)
    {
        var parseOptions = CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Latest);
        return CSharpCompilation.Create(
            assemblyName,
            sources.Select(source => CSharpSyntaxTree.ParseText(source, parseOptions)),
            BclReferences,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, optimizationLevel: OptimizationLevel.Release));
    }

    private static IReadOnlyList<MetadataReference> BclReferences { get; } = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")
            ?? throw new InvalidOperationException("Trusted platform assemblies are unavailable."))
        .Split(Path.PathSeparator)
        .Select(path => (MetadataReference)MetadataReference.CreateFromFile(path))
        .ToArray();

    private sealed class InMemoryAdditionalText : AdditionalText
    {
        private readonly SourceText text;

        public InMemoryAdditionalText(string path, string content)
        {
            Path = path;
            text = SourceText.From(content, Encoding.UTF8);
        }

        public override string Path { get; }

        public override SourceText GetText(CancellationToken cancellationToken = default) => text;
    }
}

#pragma warning restore MA0051
