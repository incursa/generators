namespace Incursa.Generators;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using Microsoft.CodeAnalysis;

#pragma warning disable MA0051 // Definition parsing stays together so diagnostics retain member/property context.

[Generator(LanguageNames.CSharp)]
public sealed class StringBackedEnumTypeSourceGenerator : IIncrementalGenerator
{
    private static readonly string[] CandidateSuffixes = new[]
    {
        ".enum.json",
        ".string_enum.json",
    };

    private readonly record struct InputFile
    {
        public InputFile(string path, string? content)
        {
            Path = path;
            Content = content;
        }

        public string Path { get; }

        public string? Content { get; }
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

        context.RegisterSourceOutput(candidateFiles.Combine(optionsProvider).Combine(integrationAvailability), static (productionContext, input) =>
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
                    GeneratorDiagnostics.ReportSkipped(productionContext, "No string-backed enum output was generated.", file.Path);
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
            catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException)
            {
                GeneratorDiagnostics.ReportValidationError(productionContext, Path.GetFileName(file.Path), ex.Message, file.Path);
            }
            catch (Exception ex)
            {
                GeneratorDiagnostics.ReportError(productionContext, $"StringBackedEnumTypeSourceGenerator failed: {ex.Message}", ex, file.Path);
            }
        });
    }

    /// <summary>
    /// Generates sources directly for command-line and test consumers.
    /// </summary>
    public IEnumerable<(string fileName, string source)>? GenerateFromFiles(
        string filePath,
        string fileContent,
        CancellationToken cancellationToken = default) =>
        Generate(filePath, fileContent, default, false, cancellationToken);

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

    private static IEnumerable<(string fileName, string source)>? Generate(
        string filePath,
        string fileContent,
        GeneratorOptions options,
        bool entityFrameworkAvailable,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return GenerateFromJson(fileContent, filePath, options, entityFrameworkAvailable, cancellationToken);
    }

    private static IEnumerable<(string fileName, string source)>? GenerateFromJson(
        string fileContent,
        string sourceFilePath,
        GeneratorOptions options,
        bool entityFrameworkAvailable,
        CancellationToken cancellationToken)
    {
        try
        {
            using var document = JsonDocument.Parse(fileContent);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                throw InvalidDefinition(sourceFilePath, "The definition root must be a JSON object.");
            }

            var name = GetRequiredString(root, "name", sourceFilePath);
            var namespaceName = GetRequiredString(root, "namespace", sourceFilePath);
            CSharpEmission.RequireIdentifier(name, "type", sourceFilePath);
            CSharpEmission.RequireNamespace(namespaceName, sourceFilePath);
            var defaultBehavior = ParseDefaultBehavior(root, sourceFilePath);
            var propertyStorage = ParsePropertyStorage(root, sourceFilePath);
            var comparison = ParseComparison(root, sourceFilePath);
            var trimInput = GetOptionalBoolean(root, "trimInput", false, sourceFilePath);
            var additionalProperties = ParseProperties(root, propertyStorage, sourceFilePath, cancellationToken);
            var enumValues = ParseValues(root, additionalProperties, propertyStorage, sourceFilePath, cancellationToken);

            var generatorParams = new StringBackedEnumTypeGenerator.GeneratorParams(
                name,
                namespaceName,
                true,
                enumValues,
                additionalProperties,
                sourceFilePath,
                options.LicenseHeader,
                defaultBehavior,
                propertyStorage,
                comparison,
                trimInput);

            var results = new List<(string fileName, string source)>();
            AddGeneratedSource(results, CSharpEmission.GeneratedFileName($"{namespaceName}.{name}.g.cs"), StringBackedEnumTypeGenerator.Generate(generatorParams, null));
            AddGeneratedSource(results, CSharpEmission.GeneratedFileName($"{namespaceName}.{name}.Data.g.cs"), StringBackedEnumTypeGenerator.GenerateDataFile(generatorParams, null));
            AddGeneratedSource(results, CSharpEmission.GeneratedFileName($"{namespaceName}.{name}.Converters.g.cs"), StringBackedEnumTypeGenerator.GenerateConvertersFile(generatorParams, null));

            if (options.GenerateValueConverters && entityFrameworkAvailable)
            {
                AddGeneratedSource(results, CSharpEmission.GeneratedFileName($"{namespaceName}.{name}ValueConverter.g.cs"), StringBackedEnumTypeGenerator.GenerateValueConverter(generatorParams, null));
            }

            return results.Count > 0 ? results : null;
        }
        catch (JsonException ex)
        {
            throw InvalidDefinition(sourceFilePath, $"Malformed JSON at line {ex.LineNumber}, byte {ex.BytePositionInLine}: {ex.Message}", ex);
        }
        catch (InvalidOperationException ex)
        {
            throw InvalidDefinition(sourceFilePath, ex.Message, ex);
        }
    }

    private static List<StringBackedEnumTypeGenerator.AdditionalPropertyDefinition> ParseProperties(
        JsonElement root,
        StringBackedEnumTypeGenerator.AdditionalPropertyStorage propertyStorage,
        string sourceFilePath,
        CancellationToken cancellationToken)
    {
        var definitions = new List<StringBackedEnumTypeGenerator.AdditionalPropertyDefinition>();
        if (!root.TryGetProperty("properties", out var propertiesElement))
        {
            return definitions;
        }

        if (propertiesElement.ValueKind != JsonValueKind.Object)
        {
            throw InvalidDefinition(sourceFilePath, "'properties' must be an object keyed by property name.");
        }

        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in propertiesElement.EnumerateObject())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!names.Add(property.Name))
            {
                throw InvalidDefinition(sourceFilePath, $"Duplicate property name '{property.Name}'.");
            }

            if (property.Value.ValueKind != JsonValueKind.Object)
            {
                throw InvalidDefinition(sourceFilePath, $"Property '{property.Name}' must be an object.");
            }

            var type = GetRequiredString(property.Value, "type", sourceFilePath, $"property '{property.Name}'");
            var required = GetOptionalBoolean(property.Value, "required", false, sourceFilePath, $"property '{property.Name}'");
            if (propertyStorage == StringBackedEnumTypeGenerator.AdditionalPropertyStorage.Catalog)
            {
                if (!StringBackedEnumTypeGenerator.TryNormalizeCatalogType(type, out var normalizedType))
                {
                    throw InvalidDefinition(sourceFilePath, $"Unsupported metadata type '{type}' for property '{property.Name}'. Catalog properties support string, bool, integral types, decimal, and nullable variants.");
                }

                type = normalizedType;
            }
            else if (required)
            {
                throw InvalidDefinition(sourceFilePath, $"Property '{property.Name}' uses 'required', which is only valid when propertyStorage is 'catalog'.");
            }

            definitions.Add(new StringBackedEnumTypeGenerator.AdditionalPropertyDefinition(type, property.Name, required));
        }

        return definitions;
    }

    private static List<StringBackedEnumTypeGenerator.EnumValueDefinition> ParseValues(
        JsonElement root,
        IReadOnlyList<StringBackedEnumTypeGenerator.AdditionalPropertyDefinition> propertyDefinitions,
        StringBackedEnumTypeGenerator.AdditionalPropertyStorage propertyStorage,
        string sourceFilePath,
        CancellationToken cancellationToken)
    {
        if (!root.TryGetProperty("values", out var valuesElement))
        {
            throw InvalidDefinition(sourceFilePath, "Required property 'values' is missing.");
        }

        if (valuesElement.ValueKind != JsonValueKind.Object)
        {
            throw InvalidDefinition(sourceFilePath, "'values' must be an object keyed by member name; the legacy array example shape is not supported.");
        }

        var values = new List<StringBackedEnumTypeGenerator.EnumValueDefinition>();
        var memberNames = new HashSet<string>(StringComparer.Ordinal);
        var propertyByName = propertyDefinitions.ToDictionary(property => property.Name, StringComparer.Ordinal);
        foreach (var member in valuesElement.EnumerateObject())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!memberNames.Add(member.Name))
            {
                throw InvalidDefinition(sourceFilePath, $"Duplicate member name '{member.Name}'.");
            }

            if (member.Value.ValueKind != JsonValueKind.Object)
            {
                throw InvalidDefinition(sourceFilePath, $"Member '{member.Name}' must be an object.");
            }

            var value = GetRequiredString(member.Value, "value", sourceFilePath, $"member '{member.Name}'");
            var displayName = GetOptionalString(member.Value, "display", member.Name, sourceFilePath, $"member '{member.Name}'");
            var documentation = GetOptionalString(member.Value, "documentation", null, sourceFilePath, $"member '{member.Name}'");
            var propertyLiterals = new Dictionary<string, string>(StringComparer.Ordinal);

            if (member.Value.TryGetProperty("properties", out var memberProperties))
            {
                if (propertyStorage != StringBackedEnumTypeGenerator.AdditionalPropertyStorage.Catalog)
                {
                    throw InvalidDefinition(sourceFilePath, $"Member '{member.Name}' provides property values, but propertyStorage is not 'catalog'.");
                }

                if (memberProperties.ValueKind != JsonValueKind.Object)
                {
                    throw InvalidDefinition(sourceFilePath, $"The properties for member '{member.Name}' must be an object.");
                }

                foreach (var propertyValue in memberProperties.EnumerateObject())
                {
                    if (!propertyByName.TryGetValue(propertyValue.Name, out var definition))
                    {
                        throw InvalidDefinition(sourceFilePath, $"Unknown property '{propertyValue.Name}' on member '{member.Name}'.");
                    }

                    if (propertyLiterals.ContainsKey(propertyValue.Name))
                    {
                        throw InvalidDefinition(sourceFilePath, $"Duplicate property '{propertyValue.Name}' on member '{member.Name}'.");
                    }

                    if (!StringBackedEnumTypeGenerator.TryFormatCatalogLiteral(propertyValue.Value, definition.Type, out var literal, out var error))
                    {
                        throw InvalidDefinition(sourceFilePath, $"Invalid value for member '{member.Name}', property '{propertyValue.Name}' ({definition.Type}): {error}");
                    }

                    propertyLiterals.Add(propertyValue.Name, literal);
                }
            }

            foreach (var requiredProperty in propertyDefinitions.Where(property => property.Required))
            {
                if (!propertyLiterals.ContainsKey(requiredProperty.Name))
                {
                    throw InvalidDefinition(sourceFilePath, $"Missing required property '{requiredProperty.Name}' on member '{member.Name}'.");
                }
            }

            values.Add(new StringBackedEnumTypeGenerator.EnumValueDefinition(value, member.Name, displayName, documentation, propertyLiterals));
        }

        if (values.Count == 0)
        {
            throw InvalidDefinition(sourceFilePath, "At least one member is required under 'values'.");
        }

        return values;
    }

    private static StringBackedEnumTypeGenerator.DefaultValueBehavior ParseDefaultBehavior(JsonElement root, string sourceFilePath)
    {
        var value = GetOptionalString(root, "defaultBehavior", "legacy", sourceFilePath);
        return value switch
        {
            "legacy" => StringBackedEnumTypeGenerator.DefaultValueBehavior.Legacy,
            "invalid" => StringBackedEnumTypeGenerator.DefaultValueBehavior.Invalid,
            _ => throw InvalidDefinition(sourceFilePath, $"Unsupported defaultBehavior '{value}'. Expected 'legacy' or 'invalid'."),
        };
    }

    private static StringBackedEnumTypeGenerator.AdditionalPropertyStorage ParsePropertyStorage(JsonElement root, string sourceFilePath)
    {
        var value = GetOptionalString(root, "propertyStorage", "legacy", sourceFilePath);
        return value switch
        {
            "legacy" => StringBackedEnumTypeGenerator.AdditionalPropertyStorage.Legacy,
            "catalog" => StringBackedEnumTypeGenerator.AdditionalPropertyStorage.Catalog,
            _ => throw InvalidDefinition(sourceFilePath, $"Unsupported propertyStorage '{value}'. Expected 'legacy' or 'catalog'."),
        };
    }

    private static StringBackedEnumTypeGenerator.ParsingComparison ParseComparison(JsonElement root, string sourceFilePath)
    {
        var value = GetOptionalString(root, "stringComparison", "ordinalIgnoreCase", sourceFilePath);
        return value switch
        {
            "ordinalIgnoreCase" => StringBackedEnumTypeGenerator.ParsingComparison.OrdinalIgnoreCase,
            "ordinal" => StringBackedEnumTypeGenerator.ParsingComparison.Ordinal,
            _ => throw InvalidDefinition(sourceFilePath, $"Unsupported stringComparison '{value}'. Expected 'ordinal' or 'ordinalIgnoreCase'."),
        };
    }

    private static string GetRequiredString(JsonElement element, string propertyName, string sourceFilePath, string? owner = null)
    {
        if (!element.TryGetProperty(propertyName, out var property))
        {
            throw InvalidDefinition(sourceFilePath, $"Required property '{propertyName}' is missing{FormatOwner(owner)}.");
        }

        if (property.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(property.GetString()))
        {
            throw InvalidDefinition(sourceFilePath, $"Property '{propertyName}'{FormatOwner(owner)} must be a non-empty string.");
        }

        return property.GetString()!;
    }

    private static string? GetOptionalString(
        JsonElement element,
        string propertyName,
        string? defaultValue,
        string sourceFilePath,
        string? owner = null)
    {
        if (!element.TryGetProperty(propertyName, out var property))
        {
            return defaultValue;
        }

        if (property.ValueKind != JsonValueKind.String)
        {
            throw InvalidDefinition(sourceFilePath, $"Property '{propertyName}'{FormatOwner(owner)} must be a string.");
        }

        return property.GetString();
    }

    private static bool GetOptionalBoolean(
        JsonElement element,
        string propertyName,
        bool defaultValue,
        string sourceFilePath,
        string? owner = null)
    {
        if (!element.TryGetProperty(propertyName, out var property))
        {
            return defaultValue;
        }

        if (property.ValueKind is not JsonValueKind.True and not JsonValueKind.False)
        {
            throw InvalidDefinition(sourceFilePath, $"Property '{propertyName}'{FormatOwner(owner)} must be a boolean.");
        }

        return property.GetBoolean();
    }

    private static void AddGeneratedSource(List<(string fileName, string source)> results, string fileName, string? source)
    {
        if (!string.IsNullOrEmpty(source))
        {
            results.Add((fileName, source!));
        }
    }

    private static InvalidDataException InvalidDefinition(string sourceFilePath, string message, Exception? innerException = null) =>
        new($"{message} (Source: {sourceFilePath})", innerException);

    private static string FormatOwner(string? owner) => string.IsNullOrEmpty(owner) ? string.Empty : $" on {owner}";
}

#pragma warning restore MA0051
