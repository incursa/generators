namespace Incursa.Generators.Tests;

using System.Collections.Immutable;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using Shouldly;

public sealed class GeneratorOptionsTests
{
    private const string Definition = """
        { "name":"OptionCode", "namespace":"Fixtures.Options", "values": { "Alpha": { "value":"ALPHA" } } }
        """;

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("false")]
    public void Value_converters_are_disabled_by_default(string? optionValue)
    {
        var result = Run(optionValue);

        result.Diagnostics.ShouldBeEmpty();
        result.GeneratedHintNames.Length.ShouldBe(3);
        result.GeneratedHintNames.ShouldNotContain(static name => name.Contains("ValueConverter", StringComparison.Ordinal));
    }

    [Fact]
    public void Value_converters_are_enabled_by_an_immutable_compiler_option()
    {
        var result = Run("true");

        result.Diagnostics.ShouldBeEmpty();
        result.GeneratedHintNames.Length.ShouldBe(4);
        result.GeneratedHintNames.ShouldContain(static name => name.Contains("ValueConverter", StringComparison.Ordinal));
    }

    [Fact]
    public void Invalid_values_report_one_stable_diagnostic_and_suppress_affected_output()
    {
        var result = Run("sometimes");

        var diagnostic = result.Diagnostics.ShouldHaveSingleItem();
        diagnostic.Id.ShouldBe("BG007");
        diagnostic.GetMessage().ShouldContain("IncursaGenerateValueConverters");
        diagnostic.GetMessage().ShouldContain("sometimes");
        result.GeneratedHintNames.ShouldBeEmpty();
    }

    [Fact]
    public void Enabled_integration_requires_its_runtime_dependency()
    {
        var result = Run("true", includeEntityFramework: false);

        var diagnostic = result.Diagnostics.ShouldHaveSingleItem();
        diagnostic.Id.ShouldBe("BG009");
        diagnostic.GetMessage().ShouldContain("ValueConverter");
        result.GeneratedHintNames.Length.ShouldBe(3);
    }

    [Fact]
    public async Task Concurrent_compilations_cannot_influence_each_other()
    {
        var enabledTask = Task.Run(() => Run("true"), TestContext.Current.CancellationToken);
        var disabledTask = Task.Run(() => Run("false"), TestContext.Current.CancellationToken);

        var results = await Task.WhenAll(enabledTask, disabledTask);

        results[0].GeneratedHintNames.Length.ShouldBe(4);
        results[1].GeneratedHintNames.Length.ShouldBe(3);
        results.SelectMany(static result => result.Diagnostics).ShouldBeEmpty();
    }

    private static RunOutcome Run(string? optionValue, bool includeEntityFramework = true)
    {
        var compilation = CSharpCompilation.Create(
            "GeneratorOptionsProbe",
            syntaxTrees: includeEntityFramework
                ? [CSharpSyntaxTree.ParseText("namespace Microsoft.EntityFrameworkCore.Storage.ValueConversion { public abstract class ValueConverter<TModel, TProvider> { } }")]
                : [],
            references: [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)]);
        var properties = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (optionValue is not null)
        {
            properties["build_property.IncursaGenerateValueConverters"] = optionValue;
        }

        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            generators:
            [
                new GeneratorOptionsDiagnosticSourceGenerator().AsSourceGenerator(),
                new StringBackedEnumTypeSourceGenerator().AsSourceGenerator(),
            ],
            additionalTexts: [new AdditionalTextValue("OptionCode.enum.json", Definition)],
            optionsProvider: new TestAnalyzerConfigOptionsProvider(properties));
        driver = driver.RunGenerators(compilation, TestContext.Current.CancellationToken);
        var runResult = driver.GetRunResult();

        return new RunOutcome(
            runResult.Diagnostics,
            runResult.Results.SelectMany(static result => result.GeneratedSources).Select(static source => source.HintName).ToImmutableArray());
    }

    private sealed record RunOutcome(ImmutableArray<Diagnostic> Diagnostics, ImmutableArray<string> GeneratedHintNames);

    private sealed class AdditionalTextValue(string path, string content) : AdditionalText
    {
        public override string Path { get; } = path;

        public override SourceText GetText(CancellationToken cancellationToken = default) => SourceText.From(content, Encoding.UTF8);
    }

    private sealed class TestAnalyzerConfigOptionsProvider(IReadOnlyDictionary<string, string> values) : AnalyzerConfigOptionsProvider
    {
        private static readonly AnalyzerConfigOptions Empty = new TestAnalyzerConfigOptions(new Dictionary<string, string>(StringComparer.Ordinal));
        private readonly AnalyzerConfigOptions globalOptions = new TestAnalyzerConfigOptions(values);

        public override AnalyzerConfigOptions GlobalOptions => globalOptions;

        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => Empty;

        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => Empty;
    }

    private sealed class TestAnalyzerConfigOptions(IReadOnlyDictionary<string, string> values) : AnalyzerConfigOptions
    {
        public override bool TryGetValue(string key, out string value) => values.TryGetValue(key, out value!);
    }
}
