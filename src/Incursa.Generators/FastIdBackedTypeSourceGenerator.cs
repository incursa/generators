
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using Microsoft.CodeAnalysis;

namespace Incursa.Generators;

[Generator(LanguageNames.CSharp)]
public sealed class FastIdBackedTypeSourceGenerator : IIncrementalGenerator
{
    private static readonly string[] CandidateSuffixes = new[]
    {
        ".fastid.json",
    };

    private readonly record struct InputFile
    {
        public string Path { get; }
        public string? Content { get; }

        public InputFile(string path, string? content)
        {
            Path = path;
            Content = content;
        }
    }

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var optionsProvider = context.AnalyzerConfigOptionsProvider
            .Select(static (provider, _) => GeneratorOptions.From(provider));
        var integrationAvailability = context.CompilationProvider
            .Select(static (compilation, _) => RuntimeIntegrationAvailability.From(compilation));

        var candidateFiles = context.AdditionalTextsProvider
            .Where(static text => IsCandidateFile(text.Path))
            .Select(static (text, cancellationToken) => new InputFile(text.Path, text.GetText(cancellationToken)?.ToString()))
            .Where(static input => !string.IsNullOrWhiteSpace(input.Content));

        var filesWithOptions = candidateFiles.Combine(optionsProvider);

        context.RegisterSourceOutput(filesWithOptions.Combine(integrationAvailability), static (productionContext, input) =>
        {
            var ((file, options), integrations) = input;
            if (!CanGenerate(productionContext, file.Path, options, integrations)) return;

            try
            {
                var generated = Generate(file.Path, file.Content!, options, integrations.EntityFramework, productionContext.CancellationToken);
                if (generated == null || !generated.Any())
                {
                    GeneratorDiagnostics.ReportSkipped(productionContext, $"No output generated for '{file.Path}'. Ensure required <FastIdBacked> elements or JSON fields are present.", file.Path);
                    return;
                }

                var addedHintNames = new HashSet<string>(StringComparer.Ordinal);
                foreach (var (fileName, source) in generated)
                {
                    productionContext.CancellationToken.ThrowIfCancellationRequested();
                    if (!addedHintNames.Add(fileName))
                    {
                        GeneratorDiagnostics.ReportDuplicateHintName(productionContext, fileName, file.Path);
                        continue;
                    }
                    productionContext.AddSource(CSharpEmission.HintName(file.Content ?? file.Path, fileName), source);
                }
            }
            catch (Exception ex)
            {
                GeneratorDiagnostics.ReportError(productionContext, $"FastIdBackedTypeSourceGenerator failed for '{file.Path}'", ex, file.Path);
            }
        });
    }

    private static bool CanGenerate(
        SourceProductionContext context,
        string filePath,
        GeneratorOptions options,
        RuntimeIntegrationAvailability integrations)
    {
        if (!options.IsValid) return false;
        if (options.EnableFastIdIntegration) return integrations.FastId;
        GeneratorDiagnostics.ReportIntegrationNotEnabled(
            context,
            "Incursa.FastId",
            "IncursaEnableFastIdIntegration",
            filePath);
        return false;
    }

    /// <summary>
    /// Public wrapper for CLI usage
    /// </summary>
    public IEnumerable<(string fileName, string source)>? GenerateFromFiles(string filePath, string fileContent, CancellationToken cancellationToken = default)
    {
        return Generate(filePath, fileContent, default, false, cancellationToken);
    }

    private static bool IsCandidateFile(string path)
    {
        for (var i = 0; i < CandidateSuffixes.Length; i++)
        {
            if (path.EndsWith(CandidateSuffixes[i], StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static IEnumerable<(string fileName, string source)>? Generate(string filePath, string fileContent, GeneratorOptions options, bool entityFrameworkAvailable, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return GenerateFromJson(fileContent, filePath, options, entityFrameworkAvailable, cancellationToken);
    }

    private static IEnumerable<(string fileName, string source)>? GenerateFromJson(string fileContent, string sourceFilePath, GeneratorOptions options, bool entityFrameworkAvailable, CancellationToken cancellationToken)
    {
        try
        {
            using var document = JsonDocument.Parse(fileContent);
            var root = document.RootElement;

            if (!root.TryGetProperty("name", out var nameElement) ||
                !root.TryGetProperty("namespace", out var namespaceElement))
            {
                throw new InvalidDataException($"Required properties 'name' and 'namespace' are missing in '{sourceFilePath}'.");
            }

            var name = nameElement.GetString();
            var namespaceName = namespaceElement.GetString();
            if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(namespaceName))
            {
                throw new InvalidDataException($"Properties 'name' and 'namespace' must be non-empty in '{sourceFilePath}'.");
            }

            CSharpEmission.RequireIdentifier(name!, "type", sourceFilePath);
            CSharpEmission.RequireNamespace(namespaceName!, sourceFilePath);

            var genParams = new FastIdBackedTypeGenerator.GeneratorParams(
                name!,
                namespaceName!,
                true,
                sourceFilePath,
                options.LicenseHeader
            );

            var generatedCode = FastIdBackedTypeGenerator.Generate(genParams, null);
            if (string.IsNullOrEmpty(generatedCode))
            {
                return null;
            }

            var fileName = CSharpEmission.GeneratedFileName($"{namespaceName!}.{name!}.g.cs");
            var results = new List<(string fileName, string source)> { (fileName, generatedCode!) };

            // Generate ValueConverter only when the compilation explicitly opts in.
            if (options.GenerateValueConverters && entityFrameworkAvailable)
            {
                var converterCode = FastIdBackedTypeGenerator.GenerateValueConverter(genParams, null);
                if (!string.IsNullOrEmpty(converterCode))
                {
                    var converterFileName = CSharpEmission.GeneratedFileName($"{namespaceName!}.{name!}ValueConverter.g.cs");
                    results.Add((converterFileName, converterCode!));
                }
            }

            return results;
        }
        catch (Exception ex)
        {
            // Decide how to handle exceptions, e.g., log them
            return null;
        }
    }
}
