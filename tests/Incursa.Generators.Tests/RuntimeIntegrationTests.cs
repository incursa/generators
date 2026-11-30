namespace Incursa.Generators.Tests;

using System.Collections.Immutable;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using Shouldly;

public sealed class RuntimeIntegrationTests
{
    private const string DtoDefinition = """
        { "name":"CustomerDto", "namespace":"Fixtures.Integrations", "properties":[{"name":"Name","type":"string","required":true}] }
        """;
    private const string FastIdDefinition = """
        { "name":"CustomerId", "namespace":"Fixtures.Integrations" }
        """;

    [Theory]
    [InlineData("Customer.dto.json", DtoDefinition, "FluentValidation", "IncursaEnableFluentValidationIntegration")]
    [InlineData("Customer.fastid.json", FastIdDefinition, "Incursa.FastId", "IncursaEnableFastIdIntegration")]
    public void Legacy_runtime_integrations_require_explicit_selection(
        string path,
        string definition,
        string integration,
        string propertyName)
    {
        var result = Run(path, definition, properties: null, dependencies: null);

        var diagnostic = result.Diagnostics.ShouldHaveSingleItem();
        diagnostic.Id.ShouldBe("BG008");
        diagnostic.GetMessage().ShouldContain(integration);
        diagnostic.GetMessage().ShouldContain(propertyName);
        result.GeneratedSources.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Customer.dto.json", DtoDefinition, "build_property.IncursaEnableFluentValidationIntegration", "FluentValidation")]
    [InlineData("Customer.fastid.json", FastIdDefinition, "build_property.IncursaEnableFastIdIntegration", "Incursa.FastId")]
    public void Selected_integrations_require_their_dependency(
        string path,
        string definition,
        string propertyName,
        string integration)
    {
        var result = Run(
            path,
            definition,
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { [propertyName] = "true" },
            dependencies: null);

        var diagnostic = result.Diagnostics.ShouldHaveSingleItem();
        diagnostic.Id.ShouldBe("BG009");
        diagnostic.GetMessage().ShouldContain(integration);
        result.GeneratedSources.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Customer.dto.json", DtoDefinition, "build_property.IncursaEnableFluentValidationIntegration", "namespace FluentValidation { public abstract class AbstractValidator<T> { } }")]
    [InlineData("Customer.fastid.json", FastIdDefinition, "build_property.IncursaEnableFastIdIntegration", "namespace Incursa { public readonly struct FastId { } }")]
    public void Selected_integrations_generate_when_the_dependency_contract_is_present(
        string path,
        string definition,
        string propertyName,
        string dependencySource)
    {
        var result = Run(
            path,
            definition,
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { [propertyName] = "true" },
            [dependencySource]);

        result.Diagnostics.ShouldBeEmpty();
        result.GeneratedSources.ShouldNotBeEmpty();
    }

    private static RunOutcome Run(
        string path,
        string definition,
        IReadOnlyDictionary<string, string>? properties,
        IReadOnlyList<string>? dependencies)
    {
        var compilation = CSharpCompilation.Create(
            "RuntimeIntegrationProbe",
            syntaxTrees: dependencies?.Select(static source => CSharpSyntaxTree.ParseText(source)) ?? [],
            references: [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)]);
        var generators = path.EndsWith(".dto.json", StringComparison.OrdinalIgnoreCase)
            ? new ISourceGenerator[]
            {
                new GeneratorOptionsDiagnosticSourceGenerator().AsSourceGenerator(),
                new DtoEntitySourceGenerator().AsSourceGenerator(),
            }
            :
            [
                new GeneratorOptionsDiagnosticSourceGenerator().AsSourceGenerator(),
                new FastIdBackedTypeSourceGenerator().AsSourceGenerator(),
            ];

        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            generators,
            additionalTexts: [new AdditionalTextValue(path, definition)],
            optionsProvider: new TestAnalyzerConfigOptionsProvider(properties));
        driver = driver.RunGenerators(compilation, TestContext.Current.CancellationToken);
        var result = driver.GetRunResult();
        return new RunOutcome(
            result.Diagnostics,
            result.Results.SelectMany(static item => item.GeneratedSources).Select(static item => item.SourceText.ToString()).ToImmutableArray());
    }

    private sealed record RunOutcome(ImmutableArray<Diagnostic> Diagnostics, ImmutableArray<string> GeneratedSources);

    private sealed class AdditionalTextValue(string path, string content) : AdditionalText
    {
        public override string Path { get; } = path;

        public override SourceText GetText(CancellationToken cancellationToken = default) => SourceText.From(content, Encoding.UTF8);
    }

    private sealed class TestAnalyzerConfigOptionsProvider(IReadOnlyDictionary<string, string>? values) : AnalyzerConfigOptionsProvider
    {
        private static readonly AnalyzerConfigOptions Empty = new TestAnalyzerConfigOptions(null);
        private readonly AnalyzerConfigOptions globalOptions = new TestAnalyzerConfigOptions(values);

        public override AnalyzerConfigOptions GlobalOptions => globalOptions;

        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => Empty;

        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => Empty;
    }

    private sealed class TestAnalyzerConfigOptions(IReadOnlyDictionary<string, string>? values) : AnalyzerConfigOptions
    {
        public override bool TryGetValue(string key, out string value)
        {
            if (values is not null && values.TryGetValue(key, out var configured))
            {
                value = configured;
                return true;
            }

            value = string.Empty;
            return false;
        }
    }
}
