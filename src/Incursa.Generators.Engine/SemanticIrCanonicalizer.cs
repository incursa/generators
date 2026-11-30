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
            if (definition.ExplicitDefaultValue is not null) writer.WriteString("defaultValue", definition.ExplicitDefaultValue);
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
            if (definition.Quantity is not null) WriteQuantity(writer, definition.Quantity);
            WriteSources(writer, "sources", definition.Sources);
            writer.WritePropertyName("storage");
            WriteType(writer, definition.Storage);
            if (definition.Transforms.Count > 0) WriteTransforms(writer, definition.Transforms);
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
            WriteStrings(writer, "historicalIdentities", member.HistoricalIdentities.Select(static item => item.Value));
            WriteStrings(writer, "parseAliases", member.ParseAliases.Select(static item => item.Value));
            WriteStrings(writer, "searchAliases", member.SearchAliases.Select(static item => item.Value));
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
            writer.WriteBoolean("unknown", member.Unknown);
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
        writer.WriteString("jsonRepresentation", encoding.JsonRepresentation);
        writer.WriteString("kind", encoding.Kind);
        if (encoding.MaximumLength is not null) writer.WriteNumber("maximumLength", encoding.MaximumLength.Value);
        writer.WriteString("normalization", encoding.Normalization);
        writer.WriteString("ordering", encoding.Ordering);
        if (encoding.Version is not null) writer.WriteString("version", encoding.Version);
        writer.WriteEndObject();
    }

    private static void WriteValidation(Utf8JsonWriter writer, IReadOnlyList<SemanticValidationRule> validation)
    {
        writer.WriteStartObject("validation");
        foreach (var rule in validation)
        {
            writer.WritePropertyName(rule.Name);
            if (rule.ExactNumber is null) writer.WriteRawValue(rule.CanonicalValue, skipInputValidation: true);
            else WriteExactNumber(writer, rule.ExactNumber);
        }

        writer.WriteEndObject();
    }

    private static void WriteQuantity(Utf8JsonWriter writer, SemanticQuantityContract quantity)
    {
        writer.WritePropertyName("quantity");
        writer.WriteStartObject();
        writer.WriteStartArray("compatibleKinds");
        foreach (var compatible in quantity.CompatibleKinds.OrderBy(static item => item, StringComparer.Ordinal)) writer.WriteStringValue(compatible);
        writer.WriteEndArray();
        writer.WriteStartObject("dimension");
        foreach (var component in quantity.Dimension.OrderBy(static item => item.Key, StringComparer.Ordinal))
        {
            writer.WriteStartObject(component.Key);
            if (string.Equals(component.Value.Denominator, "1", StringComparison.Ordinal))
            {
                writer.WriteString("kind", "integer");
                writer.WriteString("value", component.Value.Numerator);
            }
            else
            {
                writer.WriteString("denominator", component.Value.Denominator);
                writer.WriteString("kind", "rational");
                writer.WriteString("numerator", component.Value.Numerator);
            }

            writer.WriteEndObject();
        }

        writer.WriteEndObject();
        writer.WriteString("kind", quantity.Kind);
        writer.WriteEndObject();
    }

    private static void WriteTransforms(Utf8JsonWriter writer, IReadOnlyList<SemanticTransform> transforms)
    {
        writer.WriteStartArray("transforms");
        foreach (var transform in transforms)
        {
            writer.WriteStartObject();
            if (transform.Capability is not null) writer.WriteString("capability", transform.Capability);
            writer.WriteString("composition", transform.Composition);
            writer.WriteBoolean("contextRequired", transform.ContextRequired);
            writer.WriteString("direction", transform.Direction);
            WriteInterval(writer, "domain", transform.Domain);
            writer.WriteString("exactness", transform.Exactness);
            writer.WriteString("inverse", transform.Inverse);
            writer.WriteString("kind", transform.Kind switch
            {
                SemanticTransformKind.Fixed => "scale",
                SemanticTransformKind.Affine => "affine",
                SemanticTransformKind.External => "external",
                _ => throw new ArgumentOutOfRangeException(nameof(transforms)),
            });
            writer.WriteString("name", transform.Name);
            if (transform.Offset is not null)
            {
                writer.WritePropertyName("offset");
                WriteExactNumber(writer, transform.Offset);
            }

            writer.WriteString("overflow", transform.Overflow);
            WriteInterval(writer, "range", transform.Range);
            writer.WriteString("rounding", transform.Rounding);
            if (transform.Scale is not null)
            {
                writer.WritePropertyName("scale");
                WriteExactNumber(writer, transform.Scale);
            }

            writer.WriteString("target", transform.TargetDefinitionId);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    private static void WriteInterval(Utf8JsonWriter writer, string name, SemanticNumericInterval? interval)
    {
        writer.WritePropertyName(name);
        if (interval is null)
        {
            writer.WriteNullValue();
            return;
        }

        writer.WriteStartObject();
        if (interval.Maximum is not null)
        {
            writer.WritePropertyName("maximum");
            WriteExactNumber(writer, interval.Maximum);
        }

        writer.WriteBoolean("maximumInclusive", interval.MaximumInclusive);
        if (interval.Minimum is not null)
        {
            writer.WritePropertyName("minimum");
            WriteExactNumber(writer, interval.Minimum);
        }

        writer.WriteBoolean("minimumInclusive", interval.MinimumInclusive);
        writer.WriteEndObject();
    }

    private static void WriteExactNumber(Utf8JsonWriter writer, SemanticExactNumber number)
    {
        writer.WriteStartObject();
        switch (number.Kind)
        {
            case SemanticExactNumberKind.Integer:
                writer.WriteString("kind", "integer");
                writer.WriteString("value", number.Value);
                break;
            case SemanticExactNumberKind.Decimal:
                writer.WriteString("coefficient", number.Coefficient);
                writer.WriteString("kind", "decimal");
                writer.WriteNumber("scale", number.Scale!.Value);
                break;
            case SemanticExactNumberKind.Rational:
                writer.WriteString("denominator", number.Denominator);
                writer.WriteString("kind", "rational");
                writer.WriteString("numerator", number.Numerator);
                break;
            case SemanticExactNumberKind.Approximate:
                if (number.AbsoluteError is not null) writer.WriteString("absoluteError", number.AbsoluteError);
                writer.WriteString("kind", "approximate");
                writer.WriteNumber("precision", number.Precision!.Value);
                if (number.RelativeError is not null) writer.WriteString("relativeError", number.RelativeError);
                writer.WriteString("value", number.Value);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(number));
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
            if (!type.Nullable)
            {
                writer.WriteStringValue(PrimitiveName(type.Primitive.Value));
                return;
            }

            writer.WriteStartObject();
            writer.WriteString("primitive", PrimitiveName(type.Primitive.Value));
            writer.WriteBoolean("nullable", true);
            writer.WriteEndObject();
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
