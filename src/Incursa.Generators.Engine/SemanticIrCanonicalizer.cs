namespace Incursa.Generators.Engine;

using System.Text;
using System.Text.Json;

internal static class SemanticIrCanonicalizer
{
    public static string Write(SemanticIrDefinition definition)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WritePropertyName("capabilities");
            writer.WriteRawValue(definition.Capabilities.ToCanonicalJson(), skipInputValidation: true);
            writer.WriteString("defaultBehavior", definition.DefaultBehavior);
            writer.WriteString("family", definition.Family.ToString().ToLowerInvariant());
            writer.WriteString("id", definition.Id);
            WriteMetadata(writer, definition.Metadata);
            WriteMembers(writer, definition.Members);
            WriteStrings(writer, "normalization", definition.Normalization);
            writer.WriteString("openness", definition.Openness);
            writer.WriteStartObject("parsing");
            writer.WriteString("comparison", definition.Parsing.Comparison);
            writer.WriteBoolean("trim", definition.Parsing.Trim);
            writer.WriteEndObject();
            WriteParts(writer, definition.Parts);
            WriteEncoding(writer, definition.Encoding);
            WriteSources(writer, "sources", definition.Sources);
            writer.WritePropertyName("storage");
            WriteType(writer, definition.Storage);
            WriteValidation(writer, definition.Validation);
            writer.WriteString("version", SemanticIrModel.CurrentVersion);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void WriteMetadata(Utf8JsonWriter writer, IReadOnlyList<SemanticMetadataField> metadata)
    {
        writer.WriteStartArray("metadata");
        foreach (var field in metadata)
        {
            writer.WriteStartObject();
            writer.WriteString("name", field.Name);
            writer.WriteBoolean("required", field.Required);
            writer.WritePropertyName("type");
            WriteType(writer, field.Type);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    private static void WriteMembers(Utf8JsonWriter writer, IReadOnlyList<SemanticCatalogMember> members)
    {
        writer.WriteStartArray("members");
        foreach (var member in members)
        {
            writer.WriteStartObject();
            WriteStrings(writer, "aliases", member.Aliases.Select(static item => item.Value));
            writer.WriteStartArray("authorityIdentities");
            foreach (var identity in member.AuthorityIdentities)
            {
                writer.WriteStartObject();
                writer.WriteString("authority", identity.Authority);
                if (identity.Instance is not null) writer.WriteString("instance", identity.Instance);
                writer.WriteString("scheme", identity.Scheme);
                writer.WriteString("value", identity.Value);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteBoolean("deprecated", member.Deprecated);
            if (member.Display is not null) writer.WriteString("display", member.Display);
            writer.WriteString("identity", member.Identity);
            writer.WriteString("name", member.Name);
            writer.WriteStartObject("properties");
            foreach (var property in member.Properties.OrderBy(static item => item.Key, StringComparer.Ordinal))
            {
                writer.WritePropertyName(property.Key);
                writer.WriteRawValue(property.Value, skipInputValidation: true);
            }

            writer.WriteEndObject();
            if (member.ReplacedBy is not null) writer.WriteString("replacedBy", member.ReplacedBy);
            WriteSources(writer, "sources", member.Sources);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    private static void WriteParts(Utf8JsonWriter writer, IReadOnlyList<SemanticCompositePart> parts)
    {
        writer.WriteStartArray("parts");
        foreach (var part in parts)
        {
            writer.WriteStartObject();
            writer.WriteString("name", part.Name);
            writer.WriteBoolean("optional", part.Optional);
            writer.WritePropertyName("type");
            WriteType(writer, part.Type);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    private static void WriteEncoding(Utf8JsonWriter writer, SemanticCompositeEncoding? encoding)
    {
        writer.WritePropertyName("encoding");
        if (encoding is null)
        {
            writer.WriteNullValue();
            return;
        }

        writer.WriteStartObject();
        writer.WriteString("delimiter", encoding.Delimiter);
        writer.WriteString("escape", encoding.Escape);
        writer.WriteString("kind", encoding.Kind);
        if (encoding.MaximumLength is not null) writer.WriteNumber("maximumLength", encoding.MaximumLength.Value);
        if (encoding.Version is not null) writer.WriteString("version", encoding.Version);
        writer.WriteEndObject();
    }

    private static void WriteValidation(Utf8JsonWriter writer, IReadOnlyList<SemanticValidationRule> validation)
    {
        writer.WriteStartObject("validation");
        foreach (var rule in validation)
        {
            writer.WritePropertyName(rule.Name);
            writer.WriteRawValue(rule.CanonicalValue, skipInputValidation: true);
        }

        writer.WriteEndObject();
    }

    private static void WriteSources(Utf8JsonWriter writer, string name, IReadOnlyList<SemanticSourceReference> sources)
    {
        writer.WriteStartArray(name);
        foreach (var source in sources)
        {
            writer.WriteStartObject();
            if (source.Edition is not null) writer.WriteString("edition", source.Edition);
            if (source.Pointer is not null) writer.WriteString("pointer", source.Pointer);
            if (source.RecordId is not null) writer.WriteString("recordId", source.RecordId);
            writer.WriteString("sourceId", source.SourceId);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    private static void WriteStrings(Utf8JsonWriter writer, string name, IEnumerable<string> values)
    {
        writer.WriteStartArray(name);
        foreach (var value in values) writer.WriteStringValue(value);
        writer.WriteEndArray();
    }

    private static void WriteType(Utf8JsonWriter writer, SemanticTypeReference? type)
    {
        if (type is null)
        {
            writer.WriteNullValue();
            return;
        }

        if (type.Primitive is not null)
        {
            writer.WriteStringValue(PrimitiveName(type.Primitive.Value));
            return;
        }

        writer.WriteStartObject();
        writer.WriteString("definition", type.DefinitionId);
        writer.WriteBoolean("nullable", type.Nullable);
        writer.WriteEndObject();
    }

    private static string PrimitiveName(SemanticPrimitiveKind value) => value switch
    {
        SemanticPrimitiveKind.String => "string",
        SemanticPrimitiveKind.Boolean => "boolean",
        SemanticPrimitiveKind.Int8 => "int8",
        SemanticPrimitiveKind.Int16 => "int16",
        SemanticPrimitiveKind.Int32 => "int32",
        SemanticPrimitiveKind.Int64 => "int64",
        SemanticPrimitiveKind.UInt8 => "uint8",
        SemanticPrimitiveKind.UInt16 => "uint16",
        SemanticPrimitiveKind.UInt32 => "uint32",
        SemanticPrimitiveKind.UInt64 => "uint64",
        SemanticPrimitiveKind.Guid => "guid",
        SemanticPrimitiveKind.Date => "date",
        SemanticPrimitiveKind.Time => "time",
        SemanticPrimitiveKind.DateTime => "dateTime",
        SemanticPrimitiveKind.Duration => "duration",
        SemanticPrimitiveKind.Decimal => "decimal",
        SemanticPrimitiveKind.BigInteger => "bigInteger",
        SemanticPrimitiveKind.Rational => "rational",
        _ => throw new ArgumentOutOfRangeException(nameof(value)),
    };
}
