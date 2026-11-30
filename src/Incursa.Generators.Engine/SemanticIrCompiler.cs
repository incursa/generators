namespace Incursa.Generators.Engine;

using System.Text.Json;

public sealed class SemanticIrCompiler
{
    public SemanticIrModel? Compile(PortableDefinitionSet definitions, ICollection<GenerationDiagnostic> diagnostics)
    {
        if (definitions is null) throw new ArgumentNullException(nameof(definitions));
        if (diagnostics is null) throw new ArgumentNullException(nameof(diagnostics));
        var initialErrors = ErrorCount(diagnostics);
        var compiled = new List<SemanticIrDefinition>();
        foreach (var document in definitions.Definitions)
        {
            try
            {
                using var json = JsonDocument.Parse(document.CanonicalSemanticJson);
                ValidateKnownRootProperties(document, json.RootElement, diagnostics);
                var definition = document.Family switch
                {
                    PortableDefinitionFamily.Catalog => CompileCatalog(document, json.RootElement, diagnostics),
                    PortableDefinitionFamily.Atomic => CompileAtomic(document, json.RootElement, diagnostics),
                    PortableDefinitionFamily.Composite => CompileComposite(document, json.RootElement, diagnostics),
                    _ => throw new InvalidOperationException($"Unsupported definition family '{document.Family}'."),
                };
                if (definition is not null) compiled.Add(definition);
            }
            catch (Exception exception) when (exception is InvalidOperationException or KeyNotFoundException or FormatException or OverflowException)
            {
                Add(diagnostics, "GENV2301", "Definition contains a malformed semantic value.", document, string.Empty);
            }
        }

        ValidateReferences(compiled, diagnostics);
        return ErrorCount(diagnostics) == initialErrors ? new SemanticIrModel(compiled) : null;
    }

    private static void ValidateKnownRootProperties(
        PortableDefinitionDocument document,
        JsonElement root,
        ICollection<GenerationDiagnostic> diagnostics)
    {
        var known = new HashSet<string>(new[] { "schemaVersion", "family", "id", "capabilityProfile", "sources" }, StringComparer.Ordinal);
        foreach (var property in document.Family switch
        {
            PortableDefinitionFamily.Catalog => new[] { "openness", "defaultBehavior", "parsing", "metadata", "values" },
            PortableDefinitionFamily.Atomic => new[] { "storage", "defaultBehavior", "normalization", "validation" },
            PortableDefinitionFamily.Composite => new[] { "parts", "encoding" },
            _ => Array.Empty<string>(),
        }) known.Add(property);
        foreach (var property in root.EnumerateObject())
        {
            if (!known.Contains(property.Name))
            {
                Add(diagnostics, "GENV2301", $"Unknown {document.Family.ToString().ToLowerInvariant()} semantic property '{property.Name}'.", document, $"/{EscapePointer(property.Name)}");
            }
        }
    }

    private static SemanticIrDefinition? CompileCatalog(
        PortableDefinitionDocument document,
        JsonElement root,
        ICollection<GenerationDiagnostic> diagnostics)
    {
        var initialErrors = ErrorCount(diagnostics);
        var metadata = ParseMetadata(document, root, diagnostics);
        var members = ParseMembers(document, root, diagnostics);
        var parsing = ParseParsing(root);
        ValidateCatalogTokens(document, members, parsing, diagnostics);
        ValidateReplacements(document, members, diagnostics);
        if (ErrorCount(diagnostics) != initialErrors) return null;
        return Create(
            document,
            GetString(root, "defaultBehavior", "invalid"),
            GetString(root, "openness", "closed"),
            parsing,
            storage: null,
            normalization: Array.Empty<string>(),
            validation: Array.Empty<SemanticValidationRule>(),
            metadata,
            members,
            parts: Array.Empty<SemanticCompositePart>(),
            encoding: null,
            ParseSources(document, root, "/sources"));
    }

    private static SemanticIrDefinition? CompileAtomic(
        PortableDefinitionDocument document,
        JsonElement root,
        ICollection<GenerationDiagnostic> diagnostics)
    {
        var initialErrors = ErrorCount(diagnostics);
        var storage = root.TryGetProperty("storage", out var storageElement)
            ? ParseType(document, storageElement, "/storage", diagnostics)
            : MissingType(document, "/storage", diagnostics);
        var normalization = ParseStringArray(root, "normalization");
        ValidateNormalization(document, storage, normalization, diagnostics);
        var validation = ParseValidation(document, root, diagnostics);
        if (ErrorCount(diagnostics) != initialErrors || storage is null) return null;
        return Create(
            document,
            GetString(root, "defaultBehavior", "invalid"),
            openness: "closed",
            new SemanticParsingPolicy("ordinal", false),
            storage,
            normalization,
            validation,
            metadata: Array.Empty<SemanticMetadataField>(),
            members: Array.Empty<SemanticCatalogMember>(),
            parts: Array.Empty<SemanticCompositePart>(),
            encoding: null,
            ParseSources(document, root, "/sources"));
    }

    private static SemanticIrDefinition? CompileComposite(
        PortableDefinitionDocument document,
        JsonElement root,
        ICollection<GenerationDiagnostic> diagnostics)
    {
        var initialErrors = ErrorCount(diagnostics);
        var parts = ParseParts(document, root, diagnostics);
        ValidateParts(document, parts, diagnostics);
        var encoding = ParseEncoding(document, root, diagnostics);
        if (ErrorCount(diagnostics) != initialErrors || encoding is null) return null;
        return Create(
            document,
            defaultBehavior: "invalid",
            openness: "closed",
            new SemanticParsingPolicy("ordinal", false),
            storage: null,
            normalization: Array.Empty<string>(),
            validation: Array.Empty<SemanticValidationRule>(),
            metadata: Array.Empty<SemanticMetadataField>(),
            members: Array.Empty<SemanticCatalogMember>(),
            parts,
            encoding,
            ParseSources(document, root, "/sources"));
    }

    private static SemanticIrDefinition Create(
        PortableDefinitionDocument document,
        string defaultBehavior,
        string openness,
        SemanticParsingPolicy parsing,
        SemanticTypeReference? storage,
        IEnumerable<string> normalization,
        IEnumerable<SemanticValidationRule> validation,
        IEnumerable<SemanticMetadataField> metadata,
        IEnumerable<SemanticCatalogMember> members,
        IEnumerable<SemanticCompositePart> parts,
        SemanticCompositeEncoding? encoding,
        IEnumerable<SemanticSourceReference> sources)
    {
        var definition = new SemanticIrDefinition(
            document.Id,
            document.Family,
            defaultBehavior,
            openness,
            parsing,
            storage,
            normalization,
            validation,
            metadata,
            members,
            parts,
            encoding,
            sources,
            document.Capabilities,
            document.Locations,
            canonicalRepresentation: string.Empty);
        return new SemanticIrDefinition(
            definition.Id,
            definition.Family,
            definition.DefaultBehavior,
            definition.Openness,
            definition.Parsing,
            definition.Storage,
            definition.Normalization,
            definition.Validation,
            definition.Metadata,
            definition.Members,
            definition.Parts,
            definition.Encoding,
            definition.Sources,
            definition.Capabilities,
            definition.Locations,
            SemanticIrCanonicalizer.Write(definition));
    }

    private static IReadOnlyList<SemanticMetadataField> ParseMetadata(
        PortableDefinitionDocument document,
        JsonElement root,
        ICollection<GenerationDiagnostic> diagnostics)
    {
        if (!root.TryGetProperty("metadata", out var metadata) || metadata.ValueKind != JsonValueKind.Object) return Array.Empty<SemanticMetadataField>();
        var result = new List<SemanticMetadataField>();
        foreach (var property in metadata.EnumerateObject())
        {
            var pointer = $"/metadata/{EscapePointer(property.Name)}";
            if (!property.Value.TryGetProperty("type", out var typeElement))
            {
                Add(diagnostics, "GENV2302", $"Metadata field '{property.Name}' requires a semantic type.", document, $"{pointer}/type");
                continue;
            }

            var type = ParseType(document, typeElement, $"{pointer}/type", diagnostics);
            if (type is not null) result.Add(new SemanticMetadataField(property.Name, type, GetBoolean(property.Value, "required")));
        }

        return result;
    }

    private static IReadOnlyList<SemanticCatalogMember> ParseMembers(
        PortableDefinitionDocument document,
        JsonElement root,
        ICollection<GenerationDiagnostic> diagnostics)
    {
        if (!root.TryGetProperty("values", out var values) || values.ValueKind != JsonValueKind.Object)
        {
            Add(diagnostics, "GENV2302", "Catalog definitions require a non-empty 'values' object.", document, "/values");
            return Array.Empty<SemanticCatalogMember>();
        }

        var result = new List<SemanticCatalogMember>();
        foreach (var property in values.EnumerateObject())
        {
            var pointer = $"/values/{EscapePointer(property.Name)}";
            var identity = RequiredString(document, property.Value, "identity", pointer, diagnostics);
            if (identity is null) continue;
            var aliases = ParseAliases(document, property.Value, pointer);
            var authorities = ParseAuthorities(property.Value).OrderBy(static item => item.Authority, StringComparer.Ordinal).ThenBy(static item => item.Scheme, StringComparer.Ordinal).ThenBy(static item => item.Value, StringComparer.Ordinal).ToArray();
            var properties = ParseProperties(property.Value);
            result.Add(new SemanticCatalogMember(
                property.Name,
                identity,
                OptionalString(property.Value, "display"),
                aliases,
                authorities,
                GetBoolean(property.Value, "deprecated"),
                OptionalString(property.Value, "replacedBy"),
                properties,
                ParseSources(document, property.Value, $"{pointer}/sources"),
                document.Locations.Find(pointer),
                document.Locations.Find($"{pointer}/identity")));
        }

        if (result.Count == 0) Add(diagnostics, "GENV2302", "Catalog definitions require at least one value.", document, "/values");
        return result;
    }

    private static IReadOnlyList<SemanticAlias> ParseAliases(PortableDefinitionDocument document, JsonElement member, string pointer)
    {
        if (!member.TryGetProperty("aliases", out var aliases) || aliases.ValueKind != JsonValueKind.Array) return Array.Empty<SemanticAlias>();
        return aliases.EnumerateArray()
            .Select((item, index) => new SemanticAlias(item.GetString()!, document.Locations.Find($"{pointer}/aliases/{index}")))
            .OrderBy(static item => item.Value, StringComparer.Ordinal)
            .ToArray();
    }

    private static IReadOnlyDictionary<string, string> ParseProperties(JsonElement member)
    {
        if (!member.TryGetProperty("properties", out var properties) || properties.ValueKind != JsonValueKind.Object)
        {
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }

        return properties.EnumerateObject().OrderBy(static item => item.Name, StringComparer.Ordinal)
            .ToDictionary(static item => item.Name, static item => item.Value.GetRawText(), StringComparer.Ordinal);
    }

    private static IReadOnlyList<SemanticAuthorityIdentity> ParseAuthorities(JsonElement member)
    {
        if (!member.TryGetProperty("authorityIdentities", out var values) || values.ValueKind != JsonValueKind.Array) return Array.Empty<SemanticAuthorityIdentity>();
        return values.EnumerateArray().Select(static item => new SemanticAuthorityIdentity(
            item.GetProperty("authority").GetString()!,
            item.GetProperty("scheme").GetString()!,
            item.GetProperty("value").GetString()!,
            OptionalString(item, "instance"))).ToArray();
    }

    private static IReadOnlyList<SemanticValidationRule> ParseValidation(
        PortableDefinitionDocument document,
        JsonElement root,
        ICollection<GenerationDiagnostic> diagnostics)
    {
        if (!root.TryGetProperty("validation", out var validation) || validation.ValueKind != JsonValueKind.Object) return Array.Empty<SemanticValidationRule>();
        var result = new List<SemanticValidationRule>();
        foreach (var property in validation.EnumerateObject())
        {
            var pointer = $"/validation/{EscapePointer(property.Name)}";
            var exact = property.Name is "minimum" or "maximum"
                ? ParseExactNumber(document, property.Value, pointer, diagnostics)
                : null;
            result.Add(new SemanticValidationRule(property.Name, property.Value.GetRawText(), exact, document.Locations.Find(pointer)));
        }

        return result;
    }

    private static SemanticExactNumber? ParseExactNumber(
        PortableDefinitionDocument document,
        JsonElement value,
        string pointer,
        ICollection<GenerationDiagnostic> diagnostics)
    {
        if (value.ValueKind != JsonValueKind.Object || !value.TryGetProperty("kind", out var kindElement) || kindElement.ValueKind != JsonValueKind.String)
        {
            Add(diagnostics, "GENV2309", "Exact numbers require a supported 'kind'.", document, pointer);
            return null;
        }

        var kind = kindElement.GetString();
        try
        {
            return kind switch
            {
                "integer" => new SemanticExactNumber(SemanticExactNumberKind.Integer, Value: value.GetProperty("value").GetString()),
                "decimal" => new SemanticExactNumber(SemanticExactNumberKind.Decimal, Coefficient: value.GetProperty("coefficient").GetString(), Scale: value.GetProperty("scale").GetInt32()),
                "rational" => new SemanticExactNumber(SemanticExactNumberKind.Rational, Numerator: value.GetProperty("numerator").GetString(), Denominator: value.GetProperty("denominator").GetString()),
                "approximate" => new SemanticExactNumber(SemanticExactNumberKind.Approximate, Value: value.GetProperty("value").GetString(), Precision: value.GetProperty("precision").GetInt32(), AbsoluteError: OptionalString(value, "absoluteError")),
                _ => InvalidExactNumber(document, pointer, diagnostics),
            };
        }
        catch (InvalidOperationException)
        {
            Add(diagnostics, "GENV2309", $"Exact number '{kind}' has incompatible fields.", document, pointer);
            return null;
        }
        catch (KeyNotFoundException)
        {
            Add(diagnostics, "GENV2309", $"Exact number '{kind}' is incomplete.", document, pointer);
            return null;
        }
        catch (FormatException)
        {
            Add(diagnostics, "GENV2309", $"Exact number '{kind}' has an invalid numeric field.", document, pointer);
            return null;
        }
        catch (OverflowException)
        {
            Add(diagnostics, "GENV2309", $"Exact number '{kind}' has an out-of-range structural field.", document, pointer);
            return null;
        }
    }

    private static SemanticExactNumber? InvalidExactNumber(
        PortableDefinitionDocument document,
        string pointer,
        ICollection<GenerationDiagnostic> diagnostics)
    {
        Add(diagnostics, "GENV2309", "Unsupported exact-number kind.", document, pointer);
        return null;
    }

    private static IReadOnlyList<SemanticCompositePart> ParseParts(
        PortableDefinitionDocument document,
        JsonElement root,
        ICollection<GenerationDiagnostic> diagnostics)
    {
        if (!root.TryGetProperty("parts", out var parts) || parts.ValueKind != JsonValueKind.Array)
        {
            Add(diagnostics, "GENV2302", "Composite definitions require a non-empty 'parts' array.", document, "/parts");
            return Array.Empty<SemanticCompositePart>();
        }

        var result = new List<SemanticCompositePart>();
        var index = 0;
        foreach (var item in parts.EnumerateArray())
        {
            var pointer = $"/parts/{index++}";
            var name = RequiredString(document, item, "name", pointer, diagnostics);
            if (!item.TryGetProperty("type", out var typeElement))
            {
                Add(diagnostics, "GENV2302", "Composite parts require a semantic type.", document, $"{pointer}/type");
                continue;
            }

            var type = ParseType(document, typeElement, $"{pointer}/type", diagnostics);
            if (name is not null && type is not null) result.Add(new SemanticCompositePart(name, type, GetBoolean(item, "optional"), document.Locations.Find(pointer)));
        }

        return result;
    }

    private static SemanticCompositeEncoding? ParseEncoding(
        PortableDefinitionDocument document,
        JsonElement root,
        ICollection<GenerationDiagnostic> diagnostics)
    {
        if (!root.TryGetProperty("encoding", out var encoding) || encoding.ValueKind != JsonValueKind.Object)
        {
            Add(diagnostics, "GENV2302", "Composite definitions require an encoding.", document, "/encoding");
            return null;
        }

        var delimiter = RequiredString(document, encoding, "delimiter", "/encoding", diagnostics);
        if (delimiter is null) return null;
        return new SemanticCompositeEncoding(
            GetString(encoding, "kind", "delimited"),
            delimiter,
            GetString(encoding, "escape", "none"),
            OptionalString(encoding, "version"),
            OptionalInt32(encoding, "maximumLength"));
    }

    private static SemanticTypeReference? ParseType(
        PortableDefinitionDocument document,
        JsonElement element,
        string pointer,
        ICollection<GenerationDiagnostic> diagnostics)
    {
        if (element.ValueKind == JsonValueKind.String && TryParsePrimitive(element.GetString()!, out var primitive))
        {
            return new SemanticTypeReference(primitive, null);
        }

        if (element.ValueKind == JsonValueKind.Object
            && element.TryGetProperty("definition", out var definition)
            && definition.ValueKind == JsonValueKind.String
            && !string.IsNullOrWhiteSpace(definition.GetString()))
        {
            return new SemanticTypeReference(null, definition.GetString(), GetBoolean(element, "nullable"));
        }

        Add(diagnostics, "GENV2303", "Unsupported semantic type.", document, pointer);
        return null;
    }

    private static SemanticTypeReference? MissingType(
        PortableDefinitionDocument document,
        string pointer,
        ICollection<GenerationDiagnostic> diagnostics)
    {
        Add(diagnostics, "GENV2302", "Atomic definitions require 'storage'.", document, pointer);
        return null;
    }

    private static bool TryParsePrimitive(string value, out SemanticPrimitiveKind primitive)
    {
        var result = value switch
        {
            "string" => SemanticPrimitiveKind.String,
            "boolean" => SemanticPrimitiveKind.Boolean,
            "int8" => SemanticPrimitiveKind.Int8,
            "int16" => SemanticPrimitiveKind.Int16,
            "int32" => SemanticPrimitiveKind.Int32,
            "int64" => SemanticPrimitiveKind.Int64,
            "uint8" => SemanticPrimitiveKind.UInt8,
            "uint16" => SemanticPrimitiveKind.UInt16,
            "uint32" => SemanticPrimitiveKind.UInt32,
            "uint64" => SemanticPrimitiveKind.UInt64,
            "guid" => SemanticPrimitiveKind.Guid,
            "date" => SemanticPrimitiveKind.Date,
            "time" => SemanticPrimitiveKind.Time,
            "dateTime" => SemanticPrimitiveKind.DateTime,
            "duration" => SemanticPrimitiveKind.Duration,
            "decimal" => SemanticPrimitiveKind.Decimal,
            "bigInteger" => SemanticPrimitiveKind.BigInteger,
            "rational" => SemanticPrimitiveKind.Rational,
            _ => (SemanticPrimitiveKind)(-1),
        };
        primitive = result;
        return (int)result >= 0;
    }

    private static void ValidateCatalogTokens(
        PortableDefinitionDocument document,
        IReadOnlyList<SemanticCatalogMember> members,
        SemanticParsingPolicy parsing,
        ICollection<GenerationDiagnostic> diagnostics)
    {
        var tokens = new Dictionary<string, (string Member, SourceLocation Source)>(StringComparer.Ordinal);
        foreach (var member in members)
        {
            AddToken(member.Identity, member.Name, member.IdentitySource);
            foreach (var alias in member.Aliases) AddToken(alias.Value, member.Name, alias.Source);
        }

        void AddToken(string token, string memberName, SourceLocation source)
        {
            var normalized = parsing.Trim ? token.Trim() : token;
            if (string.Equals(parsing.Comparison, "ordinalIgnoreCase", StringComparison.Ordinal)) normalized = normalized.ToUpperInvariant();
            if (tokens.TryGetValue(normalized, out var previous))
            {
                diagnostics.Add(new GenerationDiagnostic(
                    "GENV2304",
                    GenerationDiagnosticSeverity.Error,
                    $"Catalog token '{token}' for member '{memberName}' is ambiguous with member '{previous.Member}' under the configured parsing policy.",
                    source,
                    new[] { previous.Source }));
            }
            else
            {
                tokens.Add(normalized, (memberName, source));
            }
        }
    }

    private static void ValidateReplacements(
        PortableDefinitionDocument document,
        IReadOnlyList<SemanticCatalogMember> members,
        ICollection<GenerationDiagnostic> diagnostics)
    {
        var identities = new HashSet<string>(members.Select(static item => item.Identity), StringComparer.Ordinal);
        foreach (var member in members.Where(static item => item.ReplacedBy is not null))
        {
            if (!identities.Contains(member.ReplacedBy!))
            {
                Add(diagnostics, "GENV2305", $"Replacement identity '{member.ReplacedBy}' is not declared by this catalog.", document, $"/values/{EscapePointer(member.Name)}/replacedBy");
            }
        }
    }

    private static void ValidateNormalization(
        PortableDefinitionDocument document,
        SemanticTypeReference? storage,
        IReadOnlyList<string> normalization,
        ICollection<GenerationDiagnostic> diagnostics)
    {
        var duplicates = normalization.GroupBy(static item => item, StringComparer.Ordinal).Where(static item => item.Count() > 1);
        foreach (var duplicate in duplicates)
        {
            Add(diagnostics, "GENV2306", $"Normalization rule '{duplicate.Key}' is repeated.", document, "/normalization");
        }

        var stringOnly = new[] { "trim", "upperInvariant", "lowerInvariant", "unicodeNfc" };
        if (normalization.Any(item => stringOnly.Contains(item, StringComparer.Ordinal)) && storage?.Primitive != SemanticPrimitiveKind.String)
        {
            Add(diagnostics, "GENV2306", "String normalization requires string storage.", document, "/normalization");
        }

        if (normalization.Contains("upperInvariant", StringComparer.Ordinal) && normalization.Contains("lowerInvariant", StringComparer.Ordinal))
        {
            Add(diagnostics, "GENV2306", "upperInvariant and lowerInvariant cannot both be selected.", document, "/normalization");
        }
    }

    private static void ValidateParts(
        PortableDefinitionDocument document,
        IReadOnlyList<SemanticCompositePart> parts,
        ICollection<GenerationDiagnostic> diagnostics)
    {
        foreach (var group in parts.GroupBy(static item => item.Name, StringComparer.Ordinal).Where(static item => item.Count() > 1))
        {
            var ordered = group.ToArray();
            diagnostics.Add(new GenerationDiagnostic("GENV2307", GenerationDiagnosticSeverity.Error, $"Composite part '{group.Key}' is declared more than once.", ordered[0].Source, ordered.Skip(1).Select(static item => item.Source).ToArray()));
        }

        var optionalSeen = false;
        foreach (var part in parts)
        {
            optionalSeen |= part.Optional;
            if (optionalSeen && !part.Optional)
            {
                Add(diagnostics, "GENV2308", "Required composite parts cannot follow optional parts in a positional encoding.", document, part.Source.Pointer);
            }
        }
    }

    private static void ValidateReferences(IEnumerable<SemanticIrDefinition> definitions, ICollection<GenerationDiagnostic> diagnostics)
    {
        var materialized = definitions.ToArray();
        var ids = new HashSet<string>(materialized.Select(static item => item.Id), StringComparer.Ordinal);
        foreach (var definition in materialized)
        {
            IEnumerable<(SemanticTypeReference Type, string Pointer)> references = definition.Metadata
                .Select(static item => (item.Type, $"/metadata/{EscapePointer(item.Name)}/type"))
                .Concat(definition.Parts.Select((item, index) => (item.Type, $"/parts/{index}/type")))
                .Concat(definition.Storage is null
                    ? Array.Empty<(SemanticTypeReference Type, string Pointer)>()
                    : new[] { (Type: definition.Storage, Pointer: "/storage") });
            foreach (var (type, pointer) in references.Where(static item => item.Type.DefinitionId is not null))
            {
                if (!ids.Contains(type.DefinitionId!))
                {
                    diagnostics.Add(new GenerationDiagnostic("GENV2310", GenerationDiagnosticSeverity.Error, $"Generated type reference '{type.DefinitionId}' does not resolve to a definition in this compilation.", definition.Locations.Find(pointer)));
                }
            }
        }
    }

    private static SemanticParsingPolicy ParseParsing(JsonElement root)
    {
        if (!root.TryGetProperty("parsing", out var parsing) || parsing.ValueKind != JsonValueKind.Object) return new SemanticParsingPolicy("ordinal", false);
        return new SemanticParsingPolicy(GetString(parsing, "comparison", "ordinal"), GetBoolean(parsing, "trim"));
    }

    private static IReadOnlyList<SemanticSourceReference> ParseSources(PortableDefinitionDocument document, JsonElement owner, string pointer)
    {
        if (!owner.TryGetProperty("sources", out var sources) || sources.ValueKind != JsonValueKind.Array) return Array.Empty<SemanticSourceReference>();
        return sources.EnumerateArray().Select(static item => new SemanticSourceReference(
            item.GetProperty("sourceId").GetString()!,
            OptionalString(item, "recordId"),
            OptionalString(item, "edition"),
            OptionalString(item, "pointer"))).ToArray();
    }

    private static IReadOnlyList<string> ParseStringArray(JsonElement owner, string name) =>
        owner.TryGetProperty(name, out var values) && values.ValueKind == JsonValueKind.Array
            ? values.EnumerateArray().Select(static item => item.GetString()!).ToArray()
            : Array.Empty<string>();

    private static string? RequiredString(
        PortableDefinitionDocument document,
        JsonElement owner,
        string name,
        string pointer,
        ICollection<GenerationDiagnostic> diagnostics)
    {
        if (owner.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && !string.IsNullOrEmpty(value.GetString())) return value.GetString();
        Add(diagnostics, "GENV2302", $"'{name}' must be a non-empty string.", document, $"{pointer}/{EscapePointer(name)}");
        return null;
    }

    private static string GetString(JsonElement owner, string name, string defaultValue) =>
        owner.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()! : defaultValue;

    private static string? OptionalString(JsonElement owner, string name) =>
        owner.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static bool GetBoolean(JsonElement owner, string name) =>
        owner.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;

    private static int? OptionalInt32(JsonElement owner, string name) =>
        owner.TryGetProperty(name, out var value) && value.TryGetInt32(out var result) ? result : null;

    private static void Add(
        ICollection<GenerationDiagnostic> diagnostics,
        string id,
        string message,
        PortableDefinitionDocument document,
        string pointer) => diagnostics.Add(new GenerationDiagnostic(id, GenerationDiagnosticSeverity.Error, message, document.Locations.Find(pointer)));

    private static int ErrorCount(IEnumerable<GenerationDiagnostic> diagnostics) => diagnostics.Count(static item => item.Severity == GenerationDiagnosticSeverity.Error);

    private static string EscapePointer(string value) => value.Replace("~", "~0").Replace("/", "~1");
}
