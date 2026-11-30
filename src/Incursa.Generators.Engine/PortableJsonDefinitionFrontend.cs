namespace Incursa.Generators.Engine;

using System.Text;
using System.Text.Json;

public sealed class PortableJsonDefinitionFrontend : IDefinitionFrontend<PortableDefinitionSet>
{
    private static readonly HashSet<string> ForbiddenTargetKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "attribute",
        "csharpType",
        "clrType",
        "expression",
        "namespace",
        "roslynSymbol",
    };

    public const string CurrentSchemaVersion = "2.0";

    public SemanticDocument<PortableDefinitionSet>? ParseAndValidate(
        DefinitionBatch definitions,
        ICollection<GenerationDiagnostic> diagnostics,
        CancellationToken cancellationToken)
    {
        if (definitions is null) throw new ArgumentNullException(nameof(definitions));
        if (diagnostics is null) throw new ArgumentNullException(nameof(diagnostics));
        var parsed = new List<PortableDefinitionDocument>();
        foreach (var input in definitions.Inputs)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (input.LogicalPath.EndsWith(".yaml", StringComparison.OrdinalIgnoreCase)
                || input.LogicalPath.EndsWith(".yml", StringComparison.OrdinalIgnoreCase))
            {
                diagnostics.Add(Error("GENV2110", "YAML is not a supported Generator v2 authoring frontend. Use canonical JSON.", input.LogicalPath));
                continue;
            }

            if (!input.LogicalPath.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            {
                diagnostics.Add(Error("GENV2101", "Generator v2 external definitions must use canonical JSON.", input.LogicalPath));
                continue;
            }

            var document = Parse(input, diagnostics);
            if (document is not null && ValidateFamilySuffix(input.LogicalPath, document, diagnostics)) parsed.Add(document);
        }

        var result = PortableDefinitionSet.CreateValidated(parsed, diagnostics);
        if (result is null) return null;
        return new SemanticDocument<PortableDefinitionSet>(result, CurrentSchemaVersion, result.CanonicalRepresentation)
        {
            SchemaVersion = CurrentSchemaVersion,
        };
    }

    public static PortableDefinitionDocument? NormalizePortableDocument(
        JsonElement root,
        AuthoringFrontendKind frontend,
        SourceLocation source,
        ICollection<GenerationDiagnostic> diagnostics,
        SourceMap? locations = null)
    {
        if (diagnostics is null) throw new ArgumentNullException(nameof(diagnostics));
        var errorCount = diagnostics.Count(static item => item.Severity == GenerationDiagnosticSeverity.Error);
        if (root.ValueKind != JsonValueKind.Object)
        {
            diagnostics.Add(new GenerationDiagnostic("GENV2103", GenerationDiagnosticSeverity.Error, "A Generator v2 definition must be a JSON object.", Resolve(locations, source, string.Empty)));
            return null;
        }

        var schemaVersion = GetRequiredString(root, "schemaVersion", "GENV2104", source, locations, diagnostics);
        if (schemaVersion is not null && !string.Equals(schemaVersion, CurrentSchemaVersion, StringComparison.Ordinal))
        {
            diagnostics.Add(new GenerationDiagnostic("GENV2104", GenerationDiagnosticSeverity.Error, $"Unsupported schemaVersion '{schemaVersion}'. Expected '{CurrentSchemaVersion}'.", Resolve(locations, source, "/schemaVersion")));
        }

        var familyText = GetRequiredString(root, "family", "GENV2105", source, locations, diagnostics);
        var family = ParseFamily(familyText, source, locations, diagnostics);
        var id = GetRequiredString(root, "id", "GENV2106", source, locations, diagnostics);
        if (id is not null && !IsPortableIdentifier(id))
        {
            diagnostics.Add(new GenerationDiagnostic("GENV2106", GenerationDiagnosticSeverity.Error, $"Definition ID '{id}' is not a portable identifier.", Resolve(locations, source, "/id")));
        }

        FindForbiddenKeys(root, source, locations, string.Empty, diagnostics);
        if (schemaVersion is null || family is null || id is null || diagnostics.Count(static item => item.Severity == GenerationDiagnosticSeverity.Error) != errorCount) return null;
        var capabilities = CapabilityProfileResolver.Resolve(root, family.Value, source, diagnostics, locations);
        if (capabilities is null) return null;
        return PortableDefinitionDocument.Create(id, family.Value, schemaVersion, Canonicalize(root), capabilities, frontend, source, locations);
    }

    private static PortableDefinitionDocument? Parse(DefinitionInput input, ICollection<GenerationDiagnostic> diagnostics)
    {
        var bytes = Encoding.UTF8.GetBytes(input.Content);
        if (!ValidateDuplicateKeys(bytes, input.LogicalPath, diagnostics)) return null;
        try
        {
            using var json = JsonDocument.Parse(bytes, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Disallow, MaxDepth = 128, AllowTrailingCommas = false });
            var locations = JsonSourceMapBuilder.Build(bytes, input.LogicalPath);
            return NormalizePortableDocument(json.RootElement, AuthoringFrontendKind.Json, locations.Find(string.Empty), diagnostics, locations);
        }
        catch (JsonException exception)
        {
            var (line, column, offset) = GetExceptionLocation(bytes, exception);
            diagnostics.Add(new GenerationDiagnostic(
                "GENV2102",
                GenerationDiagnosticSeverity.Error,
                $"Malformed JSON: {exception.Message}",
                new SourceLocation(input.LogicalPath, Line: line, Column: column, SpanStart: offset, SpanLength: offset < input.Content.Length ? 1 : 0)));
            return null;
        }
    }

    private static bool ValidateFamilySuffix(string path, PortableDefinitionDocument document, ICollection<GenerationDiagnostic> diagnostics)
    {
        var suffix = document.Family switch
        {
            PortableDefinitionFamily.Catalog => ".catalog.json",
            PortableDefinitionFamily.Atomic => ".atomic.json",
            PortableDefinitionFamily.Composite => ".composite.json",
            _ => throw new ArgumentOutOfRangeException(nameof(document)),
        };
        if (path.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) return true;
        diagnostics.Add(new GenerationDiagnostic(
            "GENV2111",
            GenerationDiagnosticSeverity.Error,
            $"Definition family '{document.Family.ToString().ToLowerInvariant()}' requires the '{suffix}' file suffix.",
            document.Locations.Find("/family")));
        return false;
    }

    private static bool ValidateDuplicateKeys(byte[] utf8, string path, ICollection<GenerationDiagnostic> diagnostics)
    {
        var reader = new Utf8JsonReader(utf8, new JsonReaderOptions { CommentHandling = JsonCommentHandling.Disallow, MaxDepth = 128, AllowTrailingCommas = false });
        var scopes = new Stack<HashSet<string>>();
        try
        {
            while (reader.Read())
            {
                if (reader.TokenType == JsonTokenType.StartObject) scopes.Push(new HashSet<string>(StringComparer.Ordinal));
                else if (reader.TokenType == JsonTokenType.EndObject) scopes.Pop();
                else if (reader.TokenType == JsonTokenType.PropertyName && !scopes.Peek().Add(reader.GetString()!))
                {
                    var byteOffset = checked((int)reader.TokenStartIndex);
                    var (line, column) = GetLineAndColumn(utf8, byteOffset);
                    var byteEnd = checked((int)reader.BytesConsumed);
                    while (byteEnd > byteOffset && (utf8[byteEnd - 1] == (byte)':' || char.IsWhiteSpace((char)utf8[byteEnd - 1]))) byteEnd--;
                    diagnostics.Add(new GenerationDiagnostic("GENV2107", GenerationDiagnosticSeverity.Error, $"Duplicate JSON property '{reader.GetString()}'.", new SourceLocation(
                        path,
                        Line: line,
                        Column: column,
                        SpanStart: Encoding.UTF8.GetCharCount(utf8, 0, byteOffset),
                        SpanLength: Encoding.UTF8.GetCharCount(utf8, byteOffset, byteEnd - byteOffset))));
                    return false;
                }
            }

            return true;
        }
        catch (JsonException)
        {
            return true;
        }
    }

    private static string? GetRequiredString(JsonElement root, string name, string diagnosticId, SourceLocation source, SourceMap? locations, ICollection<GenerationDiagnostic> diagnostics)
    {
        if (!root.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(value.GetString()))
        {
            diagnostics.Add(new GenerationDiagnostic(diagnosticId, GenerationDiagnosticSeverity.Error, $"Required property '{name}' must be a non-empty string.", Resolve(locations, source, $"/{name}")));
            return null;
        }

        return value.GetString();
    }

    private static PortableDefinitionFamily? ParseFamily(string? value, SourceLocation source, SourceMap? locations, ICollection<GenerationDiagnostic> diagnostics)
    {
        if (value is null) return null;
        if (string.Equals(value, "catalog", StringComparison.Ordinal)) return PortableDefinitionFamily.Catalog;
        if (string.Equals(value, "atomic", StringComparison.Ordinal)) return PortableDefinitionFamily.Atomic;
        if (string.Equals(value, "composite", StringComparison.Ordinal)) return PortableDefinitionFamily.Composite;
        diagnostics.Add(new GenerationDiagnostic("GENV2105", GenerationDiagnosticSeverity.Error, $"Unsupported definition family '{value}'.", Resolve(locations, source, "/family")));
        return null;
    }

    private static void FindForbiddenKeys(JsonElement element, SourceLocation source, SourceMap? locations, string pointer, ICollection<GenerationDiagnostic> diagnostics)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                var childPointer = $"{pointer}/{EscapePointer(property.Name)}";
                if (ForbiddenTargetKeys.Contains(property.Name))
                {
                    diagnostics.Add(new GenerationDiagnostic("GENV2109", GenerationDiagnosticSeverity.Error, $"Target-language property '{property.Name}' is not allowed in a portable definition.", Resolve(locations, source, childPointer)));
                }

                FindForbiddenKeys(property.Value, source, locations, childPointer, diagnostics);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            var index = 0;
            foreach (var item in element.EnumerateArray()) FindForbiddenKeys(item, source, locations, $"{pointer}/{index++}", diagnostics);
        }
    }

    private static string Canonicalize(JsonElement root)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = false })) WriteCanonical(writer, root, isRoot: true);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void WriteCanonical(Utf8JsonWriter writer, JsonElement element, bool isRoot = false)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (var property in element.EnumerateObject().Where(item => !isRoot || !item.NameEquals("$schema")).OrderBy(static item => item.Name, StringComparer.Ordinal))
                {
                    writer.WritePropertyName(property.Name);
                    WriteCanonical(writer, property.Value);
                }

                writer.WriteEndObject();
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in element.EnumerateArray()) WriteCanonical(writer, item);
                writer.WriteEndArray();
                break;
            case JsonValueKind.String:
                writer.WriteStringValue(element.GetString());
                break;
            case JsonValueKind.Number:
                writer.WriteRawValue(element.GetRawText(), skipInputValidation: true);
                break;
            case JsonValueKind.True:
                writer.WriteBooleanValue(true);
                break;
            case JsonValueKind.False:
                writer.WriteBooleanValue(false);
                break;
            case JsonValueKind.Null:
                writer.WriteNullValue();
                break;
            default:
                throw new InvalidDataException($"Unsupported JSON token '{element.ValueKind}'.");
        }
    }

    private static bool IsPortableIdentifier(string value)
    {
        if (value.Length is 0 or > 256 || !IsAsciiLetter(value[0])) return false;
        return value.Skip(1).All(static character => IsAsciiLetter(character) || character is >= '0' and <= '9' || character is '.' or '_' or '-');
    }

    private static bool IsAsciiLetter(char value) => value is >= 'A' and <= 'Z' or >= 'a' and <= 'z';

    private static string EscapePointer(string value) => value.Replace("~", "~0").Replace("/", "~1");

    private static (int Line, int Column) GetLineAndColumn(byte[] bytes, int offset)
    {
        var line = 1;
        var lineStart = 0;
        for (var index = 0; index < offset; index++)
        {
            if (bytes[index] == (byte)'\n')
            {
                line++;
                lineStart = index + 1;
            }
        }

        return (line, Encoding.UTF8.GetCharCount(bytes, lineStart, offset - lineStart) + 1);
    }

    private static (int Line, int Column, int Offset) GetExceptionLocation(byte[] bytes, JsonException exception)
    {
        var targetLine = checked((int)(exception.LineNumber ?? 0));
        var lineStart = 0;
        var currentLine = 0;
        while (currentLine < targetLine && lineStart < bytes.Length)
        {
            var next = Array.IndexOf(bytes, (byte)'\n', lineStart);
            if (next < 0) break;
            lineStart = next + 1;
            currentLine++;
        }

        var offset = Math.Min(bytes.Length, lineStart + checked((int)(exception.BytePositionInLine ?? 0)));
        var (line, column) = GetLineAndColumn(bytes, offset);
        return (line, column, Encoding.UTF8.GetCharCount(bytes, 0, offset));
    }

    private static SourceLocation Resolve(SourceMap? locations, SourceLocation source, string pointer) =>
        locations?.Find(pointer) ?? source with { Pointer = pointer };

    private static GenerationDiagnostic Error(string id, string message, string path) =>
        new(id, GenerationDiagnosticSeverity.Error, message, new SourceLocation(path));
}
