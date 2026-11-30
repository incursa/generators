namespace Incursa.Generators;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using Microsoft.CodeAnalysis;

[Generator(LanguageNames.CSharp)]
public sealed class NumberBackedEnumTypeSourceGenerator : IIncrementalGenerator
{
    private static readonly string[] CandidateSuffixes = new[]
    {
        ".number_enum.json",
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
            if (!options.IsValid)
            {
                return;
            }

            try
            {
                var generated = Generate(file.Path, file.Content!, options, integrations.EntityFramework, productionContext.CancellationToken);
                if (generated == null || !generated.Any())
                {
                    GeneratorDiagnostics.ReportSkipped(productionContext, $"No output generated for '{file.Path}'. Ensure required <NumberEnum> elements or JSON fields are present.", file.Path);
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
                GeneratorDiagnostics.ReportError(productionContext, $"NumberBackedEnumTypeSourceGenerator failed for '{file.Path}'", ex, file.Path);
            }
        });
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
                !root.TryGetProperty("namespace", out var namespaceElement) ||
                !root.TryGetProperty("values", out var valuesElement))
            {
                throw new InvalidDataException($"Required properties 'name', 'namespace', or 'values' are missing in '{sourceFilePath}'.");
            }

            var name = nameElement.GetString();
            var namespaceName = namespaceElement.GetString();
            if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(namespaceName))
            {
                throw new InvalidDataException($"Properties 'name' and 'namespace' must be non-empty in '{sourceFilePath}'.");
            }

            CSharpEmission.RequireIdentifier(name!, "type", sourceFilePath);
            CSharpEmission.RequireNamespace(namespaceName!, sourceFilePath);

            var numberType = root.TryGetProperty("type", out var typeElement) ? typeElement.GetString() : "int";
            numberType ??= "int";
            if (numberType is not ("sbyte" or "byte" or "short" or "ushort" or "int" or "uint" or "long" or "ulong"))
            {
                throw new InvalidDataException($"Number-backed enums support only bounded integral storage; '{numberType}' is not supported in '{sourceFilePath}'.");
            }

            var enumValues = new List<(string Value, string Name, string? DisplayName)>();
            var identities = new HashSet<string>(StringComparer.Ordinal);
            foreach (var valueProperty in valuesElement.EnumerateObject())
            {
                cancellationToken.ThrowIfCancellationRequested();

                var valueName = valueProperty.Name;
                CSharpEmission.RequireIdentifier(valueName, "member", sourceFilePath);
                var valueObj = valueProperty.Value;
                if (!valueObj.TryGetProperty("value", out var valueElement))
                {
                    continue;
                }

                var value = valueElement.GetRawText();
                if (!CSharpEmission.TryNumericLiteral(value, numberType, out var literal, out var error))
                {
                    throw new InvalidDataException($"Invalid numeric identity for member '{valueName}' in '{sourceFilePath}': {error}");
                }

                if (!identities.Add(literal))
                {
                    throw new InvalidDataException($"Duplicate numeric identity '{value}' in '{sourceFilePath}'.");
                }
                var displayName = valueObj.TryGetProperty("display", out var displayElement)
                    ? displayElement.GetString()
                    : valueName;
                enumValues.Add((literal, valueName, displayName));
            }

            if (!enumValues.Any())
            {
                throw new InvalidDataException($"No enum values were found under 'values' in '{sourceFilePath}'.");
            }

            var additionalProperties = new List<(string Type, string Name)>();
            if (root.TryGetProperty("properties", out var propertiesElement) && propertiesElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var prop in propertiesElement.EnumerateArray())
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    var propName = prop.TryGetProperty("name", out var n) ? n.GetString() : null;
                    var propType = prop.TryGetProperty("type", out var t) ? t.GetString() : null;
                    if (!string.IsNullOrEmpty(propName) && !string.IsNullOrEmpty(propType))
                    {
                        CSharpEmission.RequireIdentifier(propName!, "property", sourceFilePath);
                        CSharpEmission.RequireTypeName(propType!, sourceFilePath);
                        additionalProperties.Add((propType!, propName!));
                    }
                }
            }

            var genParams = new NumberBackedEnumTypeGenerator.GeneratorParams(
                name!,
                namespaceName!,
                true,
                numberType ?? "int",
                enumValues,
                additionalProperties,
                sourceFilePath,
                options.LicenseHeader
            );

            var generatedCode = NumberBackedEnumTypeGenerator.Generate(genParams, null);
            if (string.IsNullOrEmpty(generatedCode))
            {
                return null;
            }

            var fileName = CSharpEmission.GeneratedFileName($"{namespaceName!}.{name!}.g.cs");
            var results = new List<(string fileName, string source)> { (fileName, generatedCode!) };

            // Generate ValueConverter only when the compilation explicitly opts in.
            if (options.GenerateValueConverters && entityFrameworkAvailable)
            {
                var converterCode = NumberBackedEnumTypeGenerator.GenerateValueConverter(genParams, null);
                if (!string.IsNullOrEmpty(converterCode))
                {
                    var converterFileName = CSharpEmission.GeneratedFileName($"{namespaceName!}.{name!}ValueConverter.g.cs");
                    results.Add((converterFileName, converterCode!));
                }
            }

            return results;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
