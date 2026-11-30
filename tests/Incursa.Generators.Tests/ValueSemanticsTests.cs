namespace Incursa.Generators.Tests;

using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Shouldly;

public sealed class ValueSemanticsTests
{
    [Fact]
    public void Closed_numeric_catalog_reserves_default_and_round_trips_exact_identity()
    {
        const string definition = """
            {
              "name":"Priority",
              "namespace":"Fixtures.Values",
              "type":"ulong",
              "values":{
                "None":{"value":0,"display":"No priority"},
                "High":{"value":18446744073709551615,"display":"High"}
              }
            }
            """;
        var source = new NumberBackedEnumTypeSourceGenerator()
            .GenerateFromFiles("Priority.number_enum.json", definition, TestContext.Current.CancellationToken)!
            .Single().source;
        source.ShouldNotContain("Value { get; init; }");
        source.ShouldNotContain("Convert.ToDouble");

        const string probe = """
            namespace Fixtures.Values;
            public static class ClosedCatalogProbe
            {
                public static void Run()
                {
                    if (System.Runtime.CompilerServices.Unsafe.SizeOf<Priority>() != 4) throw new System.Exception("catalog layout regressed");
                    if (default(Priority).IsDefined) throw new System.Exception("default aliased a member");
                    try { _ = default(Priority).Value; throw new System.Exception("undefined value did not fail"); }
                    catch (System.InvalidOperationException) { }
                    if (!Priority.None.IsDefined || Priority.None.Value != 0UL || Priority.None == default) throw new System.Exception("declared zero/None aliased default");
                    if (Priority.AllValues.Count != 2 || Priority.TryFromValue(7UL).HasValue) throw new System.Exception("closed membership failed");
                    try { _ = Priority.FromValue(7UL); throw new System.Exception("undeclared value was accepted"); }
                    catch (System.ArgumentOutOfRangeException) { }
                    if (!(default(Priority).CompareTo(Priority.None) < 0) || default(Priority).GetHashCode() != 0) throw new System.Exception("invalid ordering/hash failed");

                    var json = System.Text.Json.JsonSerializer.Serialize(Priority.High);
                    if (json != "18446744073709551615") throw new System.Exception("numeric precision was lost: " + json);
                    if (System.Text.Json.JsonSerializer.Deserialize<Priority>(json) != Priority.High) throw new System.Exception("numeric JSON round trip failed");
                    var map = new System.Collections.Generic.Dictionary<Priority, int> { [Priority.High] = 1 };
                    var mapJson = System.Text.Json.JsonSerializer.Serialize(map);
                    if (System.Text.Json.JsonSerializer.Deserialize<System.Collections.Generic.Dictionary<Priority, int>>(mapJson)![Priority.High] != 1) throw new System.Exception("property JSON round trip failed");
                    try { _ = System.Text.Json.JsonSerializer.Serialize(default(Priority)); throw new System.Exception("undefined JSON did not fail"); }
                    catch (System.Text.Json.JsonException) { }

                    var converter = new Priority.PriorityTypeConverter();
                    try { _ = converter.ConvertFromInvariantString("7"); throw new System.Exception("invalid conversion returned default"); }
                    catch (System.FormatException) { }
                }
            }
            """;

        CompileAndInvoke([source, probe], "Fixtures.Values.ClosedCatalogProbe");
    }

    [Fact]
    public void Open_string_guid_and_composite_profiles_have_deliberate_default_semantics()
    {
        const string stringDefinition = """
            {"name":"OpenText","namespace":"Fixtures.Values","regex":"[A-Z]+"}
            """;
        var stringSource = new StringBackedTypeSourceGenerator()
            .GenerateFromFiles("OpenText.string.json", stringDefinition, TestContext.Current.CancellationToken)!
            .Single().source;

        const string guidDefinition = """
            {"name":"OpenGuid","namespace":"Fixtures.Values","defaultFormat":true}
            """;
        var guidSource = new GuidBackedTypeSourceGenerator()
            .GenerateFromFiles("OpenGuid.guid.json", guidDefinition, TestContext.Current.CancellationToken)!
            .Single().source;

        const string compositeDefinition = """
            {
              "name":"CompositeKey",
              "namespace":"Fixtures.Values",
              "separator":"-",
              "parts":[
                {"name":"Region","type":"string"},
                {"name":"Number","type":"int"}
              ]
            }
            """;
        var compositeSource = new MultiValueBackedTypeSourceGenerator()
            .GenerateFromFiles("CompositeKey.multi.json", compositeDefinition, TestContext.Current.CancellationToken)!
            .Single().source;

        const string probe = """
            namespace Fixtures.Values;
            public static class OpenValueProbe
            {
                public static void Run()
                {
                    if (default(OpenText).IsDefined) throw new System.Exception("string default must be invalid");
                    if (OpenText.TryParse("123", out var failedText) || failedText.IsDefined) throw new System.Exception("string parse failure became a value");
                    var text = OpenText.Parse("CODE");
                    if (!text.IsDefined || text.Value != "CODE") throw new System.Exception("open string failed");
                    if (System.Text.Json.JsonSerializer.Deserialize<OpenText>(System.Text.Json.JsonSerializer.Serialize(text)) != text) throw new System.Exception("open string JSON failed");
                    try { _ = new OpenText.OpenTextTypeConverter().ConvertFromInvariantString("123"); throw new System.Exception("invalid string conversion returned default"); }
                    catch (System.FormatException) { }

                    if (!default(OpenGuid).IsDefined || default(OpenGuid) != OpenGuid.Empty) throw new System.Exception("GUID storage default is not deliberate Empty");
                    if (System.Text.Json.JsonSerializer.Deserialize<OpenGuid>(System.Text.Json.JsonSerializer.Serialize(default(OpenGuid))) != OpenGuid.Empty) throw new System.Exception("GUID default JSON failed");
                    try { _ = new OpenGuid.OpenGuidTypeConverter().ConvertFromInvariantString("not-a-guid"); throw new System.Exception("invalid GUID conversion returned Empty"); }
                    catch (System.FormatException) { }

                    if (default(CompositeKey).IsDefined) throw new System.Exception("composite default must be invalid");
                    if (CompositeKey.TryParse("broken", out var failedComposite) || failedComposite.IsDefined) throw new System.Exception("composite parse failure became a value");
                    var composite = CompositeKey.Parse("WEST-42");
                    if (!composite.IsDefined || composite.Value != "WEST-42") throw new System.Exception("composite canonical value failed");
                    if (System.Text.Json.JsonSerializer.Deserialize<CompositeKey>(System.Text.Json.JsonSerializer.Serialize(composite)) != composite) throw new System.Exception("composite JSON failed");
                    try { _ = System.Text.Json.JsonSerializer.Serialize(default(CompositeKey)); throw new System.Exception("undefined composite JSON did not fail"); }
                    catch (System.InvalidOperationException) { }
                }
            }
            """;

        CompileAndInvoke([stringSource, guidSource, compositeSource, probe], "Fixtures.Values.OpenValueProbe");
    }

    [Fact]
    public void FastId_optional_profile_declares_storage_default_and_strict_conversion()
    {
        var source = FastIdBackedTypeGenerator.Generate(
            new FastIdBackedTypeGenerator.GeneratorParams("OpenFastId", "Fixtures.Values", true, "OpenFastId.fastid.json"),
            null).ShouldNotBeNull();

        source.ShouldContain("public bool IsDefined => true;");
        source.ShouldContain("?? throw new FormatException");
        source.ShouldNotContain("TryParse(s) ?? default");
    }

    [Fact]
    public void Number_catalog_frontends_reject_unsupported_or_duplicate_identities()
    {
        const string unsupported = """
            {"name":"Bad","namespace":"Fixtures.Values","type":"decimal","values":{"One":{"value":1}}}
            """;
        new NumberBackedEnumTypeSourceGenerator()
            .GenerateFromFiles("Bad.number_enum.json", unsupported, TestContext.Current.CancellationToken)
            .ShouldBeNull();

        var duplicateXml = System.Xml.Linq.XElement.Parse("""
            <NumberEnum name="Bad" namespace="Fixtures.Values" type="uint">
              <Value name="One" value="1" />
              <Value name="Again" value="+1" />
            </NumberEnum>
            """);
        Should.Throw<InvalidDataException>(() => NumberBackedEnumTypeGenerator.GetParams(duplicateXml, null, "Bad.xml"))
            .Message.ShouldContain("Duplicate numeric identity");
    }

    [Fact]
    public void Number_catalog_preserves_legacy_partial_metadata_initialization()
    {
        const string definition = """
            {"name":"LegacyRank","namespace":"Fixtures.Values","values":{"Low":{"value":1}},"properties":[{"name":"Category","type":"string"}]}
            """;
        var source = new NumberBackedEnumTypeSourceGenerator()
            .GenerateFromFiles("LegacyRank.number_enum.json", definition, TestContext.Current.CancellationToken)!
            .Single().source;
        const string extension = """
            namespace Fixtures.Values;
            public readonly partial record struct LegacyRank
            {
                private static partial void ProcessValue(int value, out string category) => category = value == 1 ? "low" : "other";
            }
            public static class LegacyRankProbe
            {
                public static void Run()
                {
                    if (!LegacyRank.Low.IsDefined || LegacyRank.Low.Category != "low") throw new System.Exception("legacy partial metadata failed");
                }
            }
            """;
        CompileAndInvoke([source, extension], "Fixtures.Values.LegacyRankProbe");
    }

    private static void CompileAndInvoke(IEnumerable<string> sources, string typeName)
    {
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(static path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create(
            "ValueSemanticsFixture_" + Guid.NewGuid().ToString("N"),
            sources.Select(static source => CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest))),
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, optimizationLevel: OptimizationLevel.Release));
        using var stream = new MemoryStream();
        var emit = compilation.Emit(stream, cancellationToken: TestContext.Current.CancellationToken);
        emit.Success.ShouldBeTrue(string.Join(Environment.NewLine, emit.Diagnostics));
        var assembly = Assembly.Load(stream.ToArray());
        assembly.GetType(typeName, throwOnError: true)!.GetMethod("Run", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null);
    }
}
