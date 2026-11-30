namespace Incursa.Generators;

using Microsoft.CodeAnalysis;

[Generator(LanguageNames.CSharp)]
public sealed class GeneratorOptionsDiagnosticSourceGenerator : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var options = context.AnalyzerConfigOptionsProvider
            .Select(static (provider, _) => GeneratorOptions.From(provider));
        var availability = context.CompilationProvider
            .Select(static (compilation, _) => RuntimeIntegrationAvailability.From(compilation));

        context.RegisterSourceOutput(options.Combine(availability), static (productionContext, input) =>
        {
            var (value, integrations) = input;
            GeneratorDiagnostics.ReportInvalidOption(productionContext, value);
            if (!value.IsValid) return;
            if (value.GenerateValueConverters && !integrations.EntityFramework)
            {
                GeneratorDiagnostics.ReportIntegrationDependencyMissing(
                    productionContext,
                    "Entity Framework Core",
                    "Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<TModel,TProvider>");
            }

            if (value.EnableFastIdIntegration && !integrations.FastId)
            {
                GeneratorDiagnostics.ReportIntegrationDependencyMissing(productionContext, "Incursa.FastId", "Incursa.FastId");
            }

            if (value.EnableFluentValidationIntegration && !integrations.FluentValidation)
            {
                GeneratorDiagnostics.ReportIntegrationDependencyMissing(
                    productionContext,
                    "FluentValidation",
                    "FluentValidation.AbstractValidator<T>");
            }
        });
    }
}
