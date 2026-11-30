namespace Incursa.Generators.Tool.Console;

using System.Text.Json;
using System.Text.Json.Nodes;
using Incursa.Generators.Engine;

#pragma warning disable MA0051
#pragma warning disable RCS1194

internal static class LegacyDefinitionMigrator
{
    private const string SchemaRoot = "https://schemas.incursa.com/generator/v2/";

    public static MigrationResult Migrate(string inputPath, string outputPath, CancellationToken cancellationToken)
    {
        var fullInput = Path.GetFullPath(inputPath);
        if (!File.Exists(fullInput)) return MigrationResult.Fail("Input must be an existing legacy definition file.");
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            using var document = JsonDocument.Parse(
                File.ReadAllText(fullInput),
                new JsonDocumentOptions { AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow, MaxDepth = 128 });
            RejectDuplicateKeys(document.RootElement, string.Empty);
            if (document.RootElement.ValueKind != JsonValueKind.Object) return MigrationResult.Fail("The legacy definition root must be an object.");

            var fileName = Path.GetFileName(fullInput);
            var output = fileName.EndsWith(".enum.json", StringComparison.OrdinalIgnoreCase)
                || fileName.EndsWith(".string_enum.json", StringComparison.OrdinalIgnoreCase)
                    ? MigrateStringCatalog(document.RootElement)
                : fileName.EndsWith(".number_enum.json", StringComparison.OrdinalIgnoreCase)
                    ? MigrateNumberCatalog(document.RootElement)
                : fileName.EndsWith(".guid.json", StringComparison.OrdinalIgnoreCase)
                    ? MigrateGuid(document.RootElement)
                : fileName.EndsWith(".string.json", StringComparison.OrdinalIgnoreCase)
                    ? MigrateString(document.RootElement)
                : fileName.EndsWith(".multi.json", StringComparison.OrdinalIgnoreCase)
                    ? MigrateComposite(document.RootElement)
                : throw new MigrationFailure("Supported automatic migrations are .enum.json, .string_enum.json, .number_enum.json, .guid.json, .string.json, and simple .multi.json files.", string.Empty);

            var content = Normalize(output.ToJsonString(new JsonSerializerOptions { WriteIndented = true })) + "\n";
            var diagnostics = new List<GenerationDiagnostic>();
            var logicalPath = Path.GetFileName(outputPath);
            var semantic = new SemanticIrFrontend().ParseAndValidate(
                new DefinitionBatch([new DefinitionInput(logicalPath, content)]), diagnostics, cancellationToken);
            var firstError = diagnostics.FirstOrDefault(static item => item.Severity == GenerationDiagnosticSeverity.Error);
            if (semantic is null || firstError is not null)
            {
                return MigrationResult.Fail(
                    firstError is null ? "The migrated definition did not produce semantic IR." : $"Migrated output failed {firstError.Id}: {firstError.Message}",
                    firstError?.Location?.Pointer ?? string.Empty);
            }

            return MigrationResult.Ok(content);
        }
        catch (MigrationFailure failure)
        {
            return MigrationResult.Fail(failure.Message, failure.Pointer);
        }
        catch (JsonException exception)
        {
            return MigrationResult.Fail($"Malformed JSON: {exception.Message}");
        }
    }

    private static JsonObject MigrateStringCatalog(JsonElement root)
    {
        RequireKnown(root, ["name", "namespace", "defaultBehavior", "propertyStorage", "stringComparison", "trimInput", "properties", "values"]);
        var (_, id) = ReadIdentity(root);
        var storage = OptionalString(root, "propertyStorage") ?? "legacy";
        root.TryGetProperty("properties", out var propertyElement);
        if (propertyElement.ValueKind != JsonValueKind.Undefined && propertyElement.ValueKind != JsonValueKind.Object)
            throw new MigrationFailure("Legacy catalog 'properties' must be an object.", "/properties");
        if (propertyElement.ValueKind == JsonValueKind.Object && propertyElement.EnumerateObject().Any() && !string.Equals(storage, "catalog", StringComparison.Ordinal))
            throw new MigrationFailure("Per-instance legacy properties require handwritten ProcessValue logic and cannot be migrated automatically; opt into catalog storage with explicit member values or migrate manually.", "/properties");
        if (storage is not ("legacy" or "catalog")) throw new MigrationFailure($"Unsupported propertyStorage '{storage}'.", "/propertyStorage");

        var metadata = new JsonObject();
        if (propertyElement.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in propertyElement.EnumerateObject().OrderBy(static item => item.Name, StringComparer.Ordinal))
            {
                RequireKnown(property.Value, ["type", "required"], "/properties/" + Escape(property.Name));
                var propertyPointer = "/properties/" + Escape(property.Name);
                var descriptor = new JsonObject { ["type"] = PortableType(RequiredString(property.Value, "type", propertyPointer), propertyPointer + "/type") };
                if (OptionalBoolean(property.Value, "required", false)) descriptor["required"] = true;
                metadata[property.Name] = descriptor;
            }
        }

        if (!root.TryGetProperty("values", out var values) || values.ValueKind != JsonValueKind.Object || !values.EnumerateObject().Any())
            throw new MigrationFailure("A non-empty object-map 'values' property is required.", "/values");
        var migratedValues = new JsonObject();
        foreach (var member in values.EnumerateObject())
        {
            var pointer = "/values/" + Escape(member.Name);
            RequireKnown(member.Value, ["value", "display", "documentation", "properties"], pointer);
            if (OptionalString(member.Value, "documentation") is not null)
                throw new MigrationFailure("Member documentation has no portable v2 semantic field and requires manual review.", pointer + "/documentation");
            var migrated = new JsonObject
            {
                ["identity"] = RequiredString(member.Value, "value", pointer),
                ["display"] = OptionalString(member.Value, "display") ?? member.Name,
            };
            if (member.Value.TryGetProperty("properties", out var memberProperties))
            {
                if (!string.Equals(storage, "catalog", StringComparison.Ordinal)) throw new MigrationFailure("Member property values require catalog storage.", pointer + "/properties");
                migrated["properties"] = JsonNode.Parse(memberProperties.GetRawText());
            }
            migratedValues[member.Name] = migrated;
        }

        var legacyDefault = OptionalString(root, "defaultBehavior") ?? "legacy";
        var defaultBehavior = legacyDefault switch
        {
            "legacy" => "firstDeclared",
            "invalid" => "invalid",
            _ => throw new MigrationFailure($"Unsupported defaultBehavior '{legacyDefault}'.", "/defaultBehavior"),
        };
        var comparison = OptionalString(root, "stringComparison") ?? "ordinalIgnoreCase";
        if (comparison is not ("ordinal" or "ordinalIgnoreCase")) throw new MigrationFailure($"Unsupported stringComparison '{comparison}'.", "/stringComparison");

        var result = Header("catalog", id);
        result["defaultBehavior"] = defaultBehavior;
        result["parsing"] = new JsonObject { ["comparison"] = comparison, ["trim"] = OptionalBoolean(root, "trimInput", false) };
        if (metadata.Count > 0) result["metadata"] = metadata;
        result["values"] = migratedValues;
        return result;
    }

    private static JsonObject MigrateNumberCatalog(JsonElement root)
    {
        RequireKnown(root, ["name", "namespace", "type", "properties", "values"]);
        var (_, id) = ReadIdentity(root);
        if (root.TryGetProperty("properties", out var properties)
            && (properties.ValueKind != JsonValueKind.Array || properties.GetArrayLength() > 0))
            throw new MigrationFailure("Number-enum instance properties have no member values and require manual migration.", "/properties");
        var storage = PortablePrimitive(OptionalString(root, "type") ?? "int", "/type");
        if (!IsIntegral(storage)) throw new MigrationFailure("Number-backed catalogs require bounded integral storage.", "/type");
        if (!root.TryGetProperty("values", out var values) || values.ValueKind != JsonValueKind.Object || !values.EnumerateObject().Any())
            throw new MigrationFailure("A non-empty object-map 'values' property is required.", "/values");

        var migratedValues = new JsonObject();
        foreach (var member in values.EnumerateObject())
        {
            var pointer = "/values/" + Escape(member.Name);
            RequireKnown(member.Value, ["value", "display"], pointer);
            if (!member.Value.TryGetProperty("value", out var identity) || identity.ValueKind != JsonValueKind.Number)
                throw new MigrationFailure("Numeric member identity must be a JSON integer.", pointer + "/value");
            migratedValues[member.Name] = new JsonObject
            {
                ["identity"] = JsonNode.Parse(identity.GetRawText()),
                ["display"] = OptionalString(member.Value, "display") ?? member.Name,
            };
        }

        var result = Header("catalog", id);
        result["storage"] = storage;
        result["defaultBehavior"] = "firstDeclared";
        result["values"] = migratedValues;
        return result;
    }

    private static JsonObject MigrateGuid(JsonElement root)
    {
        RequireKnown(root, ["name", "namespace", "defaultFormat"]);
        var (_, id) = ReadIdentity(root);
        if (!OptionalBoolean(root, "defaultFormat", false))
            throw new MigrationFailure("Legacy GUID values use the N format unless defaultFormat is explicitly true; portable v2 uses canonical D format, so this identity change requires manual migration.", "/defaultFormat");
        var result = Header("atomic", id);
        result["storage"] = "guid";
        result["defaultBehavior"] = "storageDefault";
        return result;
    }

    private static JsonObject MigrateString(JsonElement root)
    {
        RequireKnown(root, ["name", "namespace", "regex", "regexConst", "properties"]);
        var (_, id) = ReadIdentity(root);
        if (OptionalString(root, "regex") is not null || OptionalString(root, "regexConst") is not null)
            throw new MigrationFailure("Legacy regex validation is case-insensitive and may be culture-sensitive; migrate it manually to an explicit portable pattern.", "/regex");
        if (root.TryGetProperty("properties", out var properties)
            && (properties.ValueKind != JsonValueKind.Array || properties.GetArrayLength() > 0))
            throw new MigrationFailure("String-value instance properties require handwritten ProcessValue logic and cannot be migrated automatically.", "/properties");
        var result = Header("atomic", id);
        result["storage"] = "string";
        result["defaultBehavior"] = "invalid";
        result["validation"] = new JsonObject { ["pattern"] = "(?=[\\s\\S]*\\S)^[\\s\\S]*$" };
        return result;
    }

    private static JsonObject MigrateComposite(JsonElement root)
    {
        RequireKnown(root, ["name", "namespace", "separator", "format", "regex", "bookend", "nullIdentifier", "parts"]);
        var (_, id) = ReadIdentity(root);
        foreach (var unsupported in new[] { "format", "regex", "bookend", "nullIdentifier" })
            if (OptionalString(root, unsupported) is not null) throw new MigrationFailure($"Legacy '{unsupported}' behavior requires manual migration.", "/" + unsupported);
        var delimiter = OptionalString(root, "separator") ?? "|";
        if (delimiter.Length is < 1 or > 8) throw new MigrationFailure("Portable composite delimiters must contain one to eight characters.", "/separator");
        if (!root.TryGetProperty("parts", out var parts) || parts.ValueKind != JsonValueKind.Array || parts.GetArrayLength() == 0)
            throw new MigrationFailure("A non-empty parts array is required.", "/parts");

        var migratedParts = new JsonArray();
        var index = 0;
        foreach (var part in parts.EnumerateArray())
        {
            var pointer = $"/parts/{index++}";
            RequireKnown(part, ["name", "type", "serializedName", "constantValue", "constantTypeValue", "isNullable", "nullIdentifier"], pointer);
            if (OptionalString(part, "serializedName") is not null || OptionalString(part, "constantValue") is not null
                || OptionalString(part, "constantTypeValue") is not null || OptionalString(part, "nullIdentifier") is not null
                || OptionalBoolean(part, "isNullable", false))
                throw new MigrationFailure("Only simple required positional parts can be migrated automatically; aliases, constants, null markers, and nullable parts require manual review.", pointer);
            migratedParts.Add(new JsonObject
            {
                ["name"] = RequiredString(part, "name", pointer),
                ["type"] = PortablePrimitive(OptionalString(part, "type") ?? "string", pointer + "/type"),
            });
        }

        var result = Header("composite", id);
        result["parts"] = migratedParts;
        result["encoding"] = new JsonObject
        {
            ["kind"] = "delimited",
            ["delimiter"] = delimiter,
            ["escape"] = "none",
            ["ordering"] = "definition",
            ["normalization"] = "none",
            ["jsonRepresentation"] = "scalar",
        };
        return result;
    }

    private static JsonObject Header(string family, string id) => new()
    {
        ["$schema"] = SchemaRoot + family + ".schema.json",
        ["schemaVersion"] = "2.0",
        ["family"] = family,
        ["id"] = id,
    };

    private static (string Name, string Id) ReadIdentity(JsonElement root)
    {
        var name = RequiredString(root, "name", string.Empty);
        var namespaceName = RequiredString(root, "namespace", string.Empty);
        return (name, namespaceName + "." + name);
    }

    private static JsonNode PortableType(string type, string pointer)
    {
        var nullable = type.EndsWith("?", StringComparison.Ordinal);
        var primitive = PortablePrimitive(nullable ? type[..^1] : type, pointer);
        return nullable ? new JsonObject { ["primitive"] = primitive, ["nullable"] = true } : JsonValue.Create(primitive)!;
    }

    private static string PortablePrimitive(string type, string pointer) => type switch
    {
        "string" or "String" => "string",
        "bool" or "Boolean" => "boolean",
        "sbyte" or "SByte" => "int8",
        "short" or "Int16" => "int16",
        "int" or "Int32" => "int32",
        "long" or "Int64" => "int64",
        "byte" or "Byte" => "uint8",
        "ushort" or "UInt16" => "uint16",
        "uint" or "UInt32" => "uint32",
        "ulong" or "UInt64" => "uint64",
        "Guid" or "guid" => "guid",
        "decimal" or "Decimal" => "decimal",
        _ => throw new MigrationFailure($"Legacy type '{type}' has no safe portable primitive mapping.", pointer),
    };

    private static bool IsIntegral(string type) => type is "int8" or "int16" or "int32" or "int64" or "uint8" or "uint16" or "uint32" or "uint64";

    private static void RequireKnown(JsonElement element, IReadOnlyCollection<string> known, string pointer = "")
    {
        if (element.ValueKind != JsonValueKind.Object) throw new MigrationFailure("Expected a JSON object.", pointer);
        foreach (var property in element.EnumerateObject())
            if (!known.Contains(property.Name, StringComparer.Ordinal))
                throw new MigrationFailure($"Legacy property '{property.Name}' is not supported by automatic migration.", pointer + "/" + Escape(property.Name));
    }

    private static string RequiredString(JsonElement element, string name, string pointer)
    {
        if (!element.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(value.GetString()))
            throw new MigrationFailure($"Required property '{name}' must be a non-empty string.", pointer + "/" + Escape(name));
        return value.GetString()!;
    }

    private static string? OptionalString(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value)) return null;
        if (value.ValueKind != JsonValueKind.String) throw new MigrationFailure($"Property '{name}' must be a string.", "/" + Escape(name));
        return value.GetString();
    }

    private static bool OptionalBoolean(JsonElement element, string name, bool defaultValue)
    {
        if (!element.TryGetProperty(name, out var value)) return defaultValue;
        if (value.ValueKind is JsonValueKind.True or JsonValueKind.False) return value.GetBoolean();
        if (value.ValueKind == JsonValueKind.String && bool.TryParse(value.GetString(), out var parsed)) return parsed;
        throw new MigrationFailure($"Property '{name}' must be a boolean.", "/" + Escape(name));
    }

    private static void RejectDuplicateKeys(JsonElement element, string pointer)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in element.EnumerateObject())
            {
                if (!names.Add(property.Name)) throw new MigrationFailure($"Duplicate JSON property '{property.Name}'.", pointer + "/" + Escape(property.Name));
                RejectDuplicateKeys(property.Value, pointer + "/" + Escape(property.Name));
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            var index = 0;
            foreach (var item in element.EnumerateArray()) RejectDuplicateKeys(item, pointer + "/" + index++);
        }
    }

    private static string Escape(string value) => value.Replace("~", "~0", StringComparison.Ordinal).Replace("/", "~1", StringComparison.Ordinal);
    private static string Normalize(string value) => value.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');

    internal sealed record MigrationResult(bool Success, string? Content, string Message, string Pointer)
    {
        public static MigrationResult Ok(string content) => new(true, content, string.Empty, string.Empty);
        public static MigrationResult Fail(string message, string pointer = "") => new(false, null, message, pointer);
    }

    private sealed class MigrationFailure : Exception
    {
        public MigrationFailure(string message, string pointer) : base(message) => Pointer = pointer;
        public string Pointer { get; }
    }
}
