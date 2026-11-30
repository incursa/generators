namespace Incursa.Generators;

using Microsoft.CodeAnalysis;

[Generator(LanguageNames.CSharp)]
public sealed class GeneratorOptionsDiagnosticSourceGenerator : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var options = context.AnalyzerConfigOptionsProvider
            .Select(static (provider, _) => GeneratorOptions.From(provider));

        context.RegisterSourceOutput(options, static (productionContext, value) =>
            GeneratorDiagnostics.ReportInvalidOption(productionContext, value));
    }
}
