namespace Incursa.Generators.Engine;

using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;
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
            PortableDefinitionFamily.Catalog => new[] { "openness", "defaultBehavior", "storage", "parsing", "metadata", "values" },
            PortableDefinitionFamily.Atomic => new[] { "storage", "defaultBehavior", "defaultValue", "normalization", "validation", "transforms", "quantity" },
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
        var storage = root.TryGetProperty("storage", out var storageElement)
            ? ParseType(document, storageElement, "/storage", diagnostics)
            : new SemanticTypeReference(SemanticPrimitiveKind.String, null);
        var metadata = ParseMetadata(document, root, diagnostics);
        ValidateCatalogStorage(document, storage, diagnostics);
        var members = ParseMembers(document, root, storage, metadata, diagnostics);
        var parsing = ParseParsing(root);
        ValidateCatalogTokens(document, members, parsing, diagnostics);
        ValidateReplacements(document, members, diagnostics);
        ValidateCatalogResolution(document, members, parsing, diagnostics);
        if (ErrorCount(diagnostics) != initialErrors) return null;
        return Create(
            document,
            GetString(root, "defaultBehavior", "invalid"),
            null,
            GetString(root, "openness", "closed"),
            parsing,
            storage,
            normalization: Array.Empty<string>(),
            validation: Array.Empty<SemanticValidationRule>(),
            metadata,
            members,
            parts: Array.Empty<SemanticCompositePart>(),
            encoding: null,
            quantity: null,
            transforms: Array.Empty<SemanticTransform>(),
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
        var transforms = ParseTransforms(document, root, diagnostics);
        var quantity = ParseQuantity(document, root, diagnostics);
        if (quantity is not null && !IsNumeric(storage))
            Add(diagnostics, "GENV2324", "Quantity semantics require numeric atomic storage.", document, "/quantity");
        var defaultBehavior = GetString(root, "defaultBehavior", "invalid");
        var explicitDefaultValue = OptionalString(root, "defaultValue");
        if (string.Equals(defaultBehavior, "explicit", StringComparison.Ordinal) && explicitDefaultValue is null)
        {
            Add(diagnostics, "GENV2302", "Atomic definitions with explicit default behavior require 'defaultValue'.", document, "/defaultValue");
        }
        else if (!string.Equals(defaultBehavior, "explicit", StringComparison.Ordinal) && explicitDefaultValue is not null)
        {
            Add(diagnostics, "GENV2301", "Atomic 'defaultValue' is permitted only when defaultBehavior is 'explicit'.", document, "/defaultValue");
        }

        ValidateTransforms(document, transforms, diagnostics);
        if (ErrorCount(diagnostics) != initialErrors || storage is null) return null;
        return Create(
            document,
            defaultBehavior,
            explicitDefaultValue,
            openness: "closed",
            new SemanticParsingPolicy("ordinal", false),
            storage,
            normalization,
            validation,
            metadata: Array.Empty<SemanticMetadataField>(),
            members: Array.Empty<SemanticCatalogMember>(),
            parts: Array.Empty<SemanticCompositePart>(),
            encoding: null,
            quantity,
            transforms,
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
        ValidateEncoding(document, encoding, diagnostics);
        if (ErrorCount(diagnostics) != initialErrors || encoding is null) return null;
        return Create(
            document,
            defaultBehavior: "invalid",
            explicitDefaultValue: null,
            openness: "closed",
            new SemanticParsingPolicy("ordinal", false),
            storage: null,
            normalization: Array.Empty<string>(),
            validation: Array.Empty<SemanticValidationRule>(),
            metadata: Array.Empty<SemanticMetadataField>(),
            members: Array.Empty<SemanticCatalogMember>(),
            parts,
            encoding,
            quantity: null,
            transforms: Array.Empty<SemanticTransform>(),
            ParseSources(document, root, "/sources"));
    }

    private static SemanticIrDefinition Create(
        PortableDefinitionDocument document,
        string defaultBehavior,
        string? explicitDefaultValue,
        string openness,
        SemanticParsingPolicy parsing,
        SemanticTypeReference? storage,
        IEnumerable<string> normalization,
        IEnumerable<SemanticValidationRule> validation,
        IEnumerable<SemanticMetadataField> metadata,
        IEnumerable<SemanticCatalogMember> members,
        IEnumerable<SemanticCompositePart> parts,
        SemanticCompositeEncoding? encoding,
        SemanticQuantityContract? quantity,
        IEnumerable<SemanticTransform> transforms,
        IEnumerable<SemanticSourceReference> sources)
    {
        var definition = new SemanticIrDefinition(
            document.Id,
            document.Family,
            defaultBehavior,
            explicitDefaultValue,
            openness,
            parsing,
            storage,
            normalization,
            validation,
            metadata,
            members,
            parts,
            encoding,
            quantity,
            transforms,
            sources,
            document.Capabilities,
            document.Locations,
            canonicalRepresentation: string.Empty);
        return new SemanticIrDefinition(
            definition.Id,
            definition.Family,
            definition.DefaultBehavior,
            definition.ExplicitDefaultValue,
            definition.Openness,
            definition.Parsing,
            definition.Storage,
            definition.Normalization,
            definition.Validation,
            definition.Metadata,
            definition.Members,
            definition.Parts,
            definition.Encoding,
            definition.Quantity,
            definition.Transforms,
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
            if (type is not null)
            {
                var required = GetBoolean(property.Value, "required");
                if (!required && !type.Nullable)
                {
                    Add(diagnostics, "GENV2319", $"Optional metadata field '{property.Name}' must declare a nullable semantic type so absence is explicit.", document, $"{pointer}/type");
                }
                result.Add(new SemanticMetadataField(property.Name, type, required));
            }
        }

        return result;
    }

    private static IReadOnlyList<SemanticCatalogMember> ParseMembers(
        PortableDefinitionDocument document,
        JsonElement root,
        SemanticTypeReference? storage,
        IReadOnlyList<SemanticMetadataField> metadata,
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
            if (property.Value.ValueKind != JsonValueKind.Object)
            {
                Add(diagnostics, "GENV2301", $"Catalog member '{property.Name}' must be an object.", document, pointer);
                continue;
            }
            ValidateObjectProperties(document, property.Value,
                new[] { "identity", "display", "aliases", "parseAliases", "searchAliases", "historicalIdentities", "authorityIdentities", "deprecated", "unknown", "replacedBy", "properties", "sources" },
                pointer, "catalog member", "GENV2301", diagnostics);
            var identity = ParseCatalogIdentity(document, property.Value, pointer, storage, diagnostics);
            if (identity is null) continue;
            var aliases = ParseAliases(document, property.Value, pointer, diagnostics);
            var searchAliases = ParseAliasArray(document, property.Value, pointer, "searchAliases", diagnostics);
            var historicalIdentities = ParseAliasArray(document, property.Value, pointer, "historicalIdentities", diagnostics);
            var authorities = ParseAuthorities(document, property.Value, pointer, diagnostics).OrderBy(static item => item.Authority, StringComparer.Ordinal).ThenBy(static item => item.Scheme, StringComparer.Ordinal).ThenBy(static item => item.Value, StringComparer.Ordinal).ToArray();
            var properties = ParseProperties(document, property.Name, property.Value, pointer, metadata, diagnostics);
            result.Add(new SemanticCatalogMember(
                property.Name,
                identity,
                OptionalString(property.Value, "display"),
                aliases,
                searchAliases,
                historicalIdentities,
                authorities,
                GetBoolean(property.Value, "deprecated"),
                GetBoolean(property.Value, "unknown"),
                OptionalString(property.Value, "replacedBy"),
                properties,
                ParseSources(document, property.Value, $"{pointer}/sources"),
                document.Locations.Find(pointer),
                document.Locations.Find($"{pointer}/identity")));
        }

        if (result.Count == 0) Add(diagnostics, "GENV2302", "Catalog definitions require at least one value.", document, "/values");
        return result;
    }

    private static IReadOnlyList<SemanticAlias> ParseAliases(
        PortableDefinitionDocument document,
        JsonElement member,
        string pointer,
        ICollection<GenerationDiagnostic> diagnostics)
    {
        var hasLegacy = member.TryGetProperty("aliases", out _);
        var hasExplicit = member.TryGetProperty("parseAliases", out _);
        if (hasLegacy && hasExplicit)
        {
            Add(diagnostics, "GENV2321", "A catalog member cannot declare both 'aliases' and 'parseAliases'. Use 'parseAliases' for new definitions.", document, $"{pointer}/parseAliases");
            return Array.Empty<SemanticAlias>();
        }

        return ParseAliasArray(document, member, pointer, hasExplicit ? "parseAliases" : "aliases", diagnostics);
    }

    private static IReadOnlyList<SemanticAlias> ParseAliasArray(
        PortableDefinitionDocument document,
        JsonElement member,
        string pointer,
        string propertyName,
        ICollection<GenerationDiagnostic> diagnostics)
    {
        if (!member.TryGetProperty(propertyName, out var aliases)) return Array.Empty<SemanticAlias>();
        if (aliases.ValueKind != JsonValueKind.Array)
        {
            Add(diagnostics, "GENV2321", $"Catalog member '{propertyName}' must be an array of non-empty strings.", document, $"{pointer}/{propertyName}");
            return Array.Empty<SemanticAlias>();
        }

        var result = new List<SemanticAlias>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var index = 0;
        foreach (var item in aliases.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String || string.IsNullOrEmpty(item.GetString()))
                Add(diagnostics, "GENV2321", $"Catalog member '{propertyName}' entries must be non-empty strings.", document, $"{pointer}/{propertyName}/{index}");
            else if (!seen.Add(item.GetString()!))
                Add(diagnostics, "GENV2321", $"Catalog member '{propertyName}' contains duplicate value '{item.GetString()}'.", document, $"{pointer}/{propertyName}/{index}");
            else
                result.Add(new SemanticAlias(item.GetString()!, document.Locations.Find($"{pointer}/{propertyName}/{index}")));
            index++;
        }

        return result
            .OrderBy(static item => item.Value, StringComparer.Ordinal)
            .ToArray();
    }

    private static IReadOnlyDictionary<string, string> ParseProperties(
        PortableDefinitionDocument document,
        string memberName,
        JsonElement member,
        string pointer,
        IReadOnlyList<SemanticMetadataField> metadata,
        ICollection<GenerationDiagnostic> diagnostics)
    {
        var fields = metadata.ToDictionary(static item => item.Name, StringComparer.Ordinal);
        if (!member.TryGetProperty("properties", out var properties) || properties.ValueKind != JsonValueKind.Object)
        {
            foreach (var field in metadata.Where(static item => item.Required))
            {
                Add(diagnostics, "GENV2319", $"Catalog member '{memberName}' is missing required metadata property '{field.Name}'.", document, $"{pointer}/properties/{EscapePointer(field.Name)}");
            }
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }

        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var property in properties.EnumerateObject().OrderBy(static item => item.Name, StringComparer.Ordinal))
        {
            var propertyPointer = $"{pointer}/properties/{EscapePointer(property.Name)}";
            if (!fields.TryGetValue(property.Name, out var field))
            {
                Add(diagnostics, "GENV2319", $"Catalog member '{memberName}' declares unknown metadata property '{property.Name}'.", document, propertyPointer);
                continue;
            }

            if (!TryValidateMetadataLiteral(property.Value, field.Type, out var canonical))
            {
                Add(diagnostics, "GENV2319", $"Catalog member '{memberName}' metadata property '{property.Name}' is incompatible with semantic type '{DescribeType(field.Type)}'.", document, propertyPointer);
                continue;
            }

            result.Add(property.Name, canonical);
        }

        foreach (var field in metadata.Where(static item => item.Required))
        {
            if (!result.ContainsKey(field.Name))
            {
                var propertyPointer = $"{pointer}/properties/{EscapePointer(field.Name)}";
                if (!properties.TryGetProperty(field.Name, out _))
                {
                    Add(diagnostics, "GENV2319", $"Catalog member '{memberName}' is missing required metadata property '{field.Name}'.", document, propertyPointer);
                }
            }
        }

        return result;
    }

    private static IReadOnlyList<SemanticAuthorityIdentity> ParseAuthorities(
        PortableDefinitionDocument document,
        JsonElement member,
        string pointer,
        ICollection<GenerationDiagnostic> diagnostics)
    {
        if (!member.TryGetProperty("authorityIdentities", out var values)) return Array.Empty<SemanticAuthorityIdentity>();
        if (values.ValueKind != JsonValueKind.Array)
        {
            Add(diagnostics, "GENV2321", "Catalog authority identities must be an array.", document, $"{pointer}/authorityIdentities");
            return Array.Empty<SemanticAuthorityIdentity>();
        }

        var result = new List<SemanticAuthorityIdentity>();
        var index = 0;
        foreach (var item in values.EnumerateArray())
        {
            var itemPointer = $"{pointer}/authorityIdentities/{index}";
            if (item.ValueKind != JsonValueKind.Object)
            {
                Add(diagnostics, "GENV2321", "An authority identity must be an object.", document, itemPointer);
                index++;
                continue;
            }
            ValidateObjectProperties(document, item, new[] { "authority", "scheme", "value", "instance" }, itemPointer, "authority identity", "GENV2321", diagnostics);
            if (!TryNonEmpty(item, "authority", out var authority)
                | !TryNonEmpty(item, "scheme", out var scheme)
                | !TryNonEmpty(item, "value", out var value))
            {
                Add(diagnostics, "GENV2321", "Authority identities require non-empty authority, scheme, and value strings.", document, itemPointer);
                index++;
                continue;
            }
            var instance = OptionalString(item, "instance");
            if (item.TryGetProperty("instance", out _) && string.IsNullOrEmpty(instance))
            {
                Add(diagnostics, "GENV2321", "Authority identity instance must be a non-empty string when present.", document, $"{itemPointer}/instance");
                index++;
                continue;
            }
            result.Add(new SemanticAuthorityIdentity(authority, scheme, value, instance, document.Locations.Find(itemPointer)));
            index++;
        }
        return result;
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
            ValidateExactNumberProperties(document, value, kind, pointer, diagnostics);
            var result = kind switch
            {
                "integer" => new SemanticExactNumber(SemanticExactNumberKind.Integer, Value: value.GetProperty("value").GetString()),
                "decimal" => new SemanticExactNumber(SemanticExactNumberKind.Decimal, Coefficient: value.GetProperty("coefficient").GetString(), Scale: value.GetProperty("scale").GetInt32()),
                "rational" => new SemanticExactNumber(SemanticExactNumberKind.Rational, Numerator: value.GetProperty("numerator").GetString(), Denominator: value.GetProperty("denominator").GetString()),
                "approximate" => new SemanticExactNumber(SemanticExactNumberKind.Approximate, Value: value.GetProperty("value").GetString(), Precision: value.GetProperty("precision").GetInt32(), AbsoluteError: OptionalString(value, "absoluteError"), RelativeError: OptionalString(value, "relativeError")),
                _ => InvalidExactNumber(document, pointer, diagnostics),
            };
            if (result is not null && !ValidateExactNumber(document, result, pointer, diagnostics)) return null;
            return result;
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

    private static bool ValidateExactNumber(
        PortableDefinitionDocument document,
        SemanticExactNumber number,
        string pointer,
        ICollection<GenerationDiagnostic> diagnostics)
    {
        var message = number.Kind switch
        {
            SemanticExactNumberKind.Integer => IsCanonicalInteger(number.Value) ? null : "Integer exact numbers require canonical base-10 digits.",
            SemanticExactNumberKind.Decimal => ValidateDecimal(number),
            SemanticExactNumberKind.Rational => ValidateRational(number),
            SemanticExactNumberKind.Approximate => ValidateApproximate(number),
            _ => throw new ArgumentOutOfRangeException(nameof(number)),
        };
        if (message is not null)
        {
            Add(diagnostics, "GENV2313", message, document, pointer);
            return false;
        }

        return true;
    }

    private static string? ValidateDecimal(SemanticExactNumber number)
    {
        if (!IsCanonicalInteger(number.Coefficient) || number.Scale is null || number.Scale < 0) return "Decimal exact numbers require a canonical coefficient and nonnegative scale.";
        return number.Scale > 0 && number.Coefficient!.EndsWith("0", StringComparison.Ordinal)
            ? "Decimal exact numbers must not contain redundant trailing coefficient zeroes."
            : null;
    }

    private static string? ValidateRational(SemanticExactNumber number)
    {
        if (!IsCanonicalInteger(number.Numerator) || !IsCanonicalUnsignedInteger(number.Denominator)) return "Rational exact numbers require canonical numerator and positive denominator digits.";
        var numerator = BigInteger.Parse(number.Numerator!, NumberStyles.Integer, CultureInfo.InvariantCulture);
        var denominator = BigInteger.Parse(number.Denominator!, NumberStyles.None, CultureInfo.InvariantCulture);
        if (denominator <= BigInteger.Zero) return "Rational denominators must be greater than zero.";
        return BigInteger.GreatestCommonDivisor(BigInteger.Abs(numerator), denominator) != BigInteger.One
            ? "Rational exact numbers must be reduced to lowest terms."
            : null;
    }

    private static string? ValidateApproximate(SemanticExactNumber number)
    {
        if (!IsCanonicalApproximate(number.Value) || number.Precision is null || number.Precision <= 0) return "Approximate numbers require a canonical value and positive precision.";
        var errorCount = (number.AbsoluteError is null ? 0 : 1) + (number.RelativeError is null ? 0 : 1);
        if (errorCount != 1) return "Approximate numbers require exactly one absoluteError or relativeError value.";
        var error = number.AbsoluteError ?? number.RelativeError;
        return !IsCanonicalApproximate(error) || error!.StartsWith("-", StringComparison.Ordinal) || IsNumericZero(error)
            ? "Approximation error metadata must be canonical and greater than zero."
            : null;
    }

    private static bool IsCanonicalInteger(string? value) =>
        value is not null && Regex.IsMatch(value, "^-?(0|[1-9][0-9]*)$", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, TimeSpan.FromSeconds(1));

    private static bool IsCanonicalUnsignedInteger(string? value) =>
        value is not null && Regex.IsMatch(value, "^(0|[1-9][0-9]*)$", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, TimeSpan.FromSeconds(1));

    private static bool IsCanonicalApproximate(string? value) =>
        value is not null && Regex.IsMatch(value, "^-?(0|[1-9][0-9]*)(\\.[0-9]*[1-9])?([eE][+-]?(0|[1-9][0-9]*))?$", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, TimeSpan.FromSeconds(1));

    private static bool IsNumericZero(string value)
    {
        var mantissa = value.TrimStart('-').Split('e', 'E')[0];
        return mantissa.All(static character => character is '0' or '.');
    }

    private static SemanticExactNumber? InvalidExactNumber(
        PortableDefinitionDocument document,
        string pointer,
        ICollection<GenerationDiagnostic> diagnostics)
    {
        Add(diagnostics, "GENV2309", "Unsupported exact-number kind.", document, pointer);
        return null;
    }

    private static void ValidateExactNumberProperties(
        PortableDefinitionDocument document,
        JsonElement value,
        string? kind,
        string pointer,
        ICollection<GenerationDiagnostic> diagnostics)
    {
        var allowed = kind switch
        {
            "integer" => new[] { "kind", "value" },
            "decimal" => new[] { "kind", "coefficient", "scale" },
            "rational" => new[] { "kind", "numerator", "denominator" },
            "approximate" => new[] { "kind", "value", "precision", "absoluteError", "relativeError" },
            _ => Array.Empty<string>(),
        };
        ValidateObjectProperties(document, value, allowed, pointer, "exact number", "GENV2313", diagnostics);
    }

    private static IReadOnlyList<SemanticTransform> ParseTransforms(
        PortableDefinitionDocument document,
        JsonElement root,
        ICollection<GenerationDiagnostic> diagnostics)
    {
        if (!root.TryGetProperty("transforms", out var transforms)) return Array.Empty<SemanticTransform>();
        if (transforms.ValueKind != JsonValueKind.Array)
        {
            Add(diagnostics, "GENV2311", "'transforms' must be an array.", document, "/transforms");
            return Array.Empty<SemanticTransform>();
        }

        var result = new List<SemanticTransform>();
        var index = 0;
        foreach (var item in transforms.EnumerateArray())
        {
            var pointer = $"/transforms/{index++}";
            var transform = ParseTransform(document, item, pointer, diagnostics);
            if (transform is not null) result.Add(transform);
        }

        return result;
    }

    private static SemanticQuantityContract? ParseQuantity(
        PortableDefinitionDocument document,
        JsonElement root,
        ICollection<GenerationDiagnostic> diagnostics)
    {
        if (!root.TryGetProperty("quantity", out var quantity)) return null;
        if (quantity.ValueKind != JsonValueKind.Object)
        {
            Add(diagnostics, "GENV2324", "'quantity' must be an object.", document, "/quantity");
            return null;
        }

        ValidateObjectProperties(document, quantity, new[] { "kind", "dimension", "compatibleKinds" }, "/quantity", "quantity", "GENV2324", diagnostics);
        var kind = RequiredString(document, quantity, "kind", "/quantity", diagnostics);
        if (!quantity.TryGetProperty("dimension", out var dimension) || dimension.ValueKind != JsonValueKind.Object)
        {
            Add(diagnostics, "GENV2324", "Quantity requires a non-empty 'dimension' object.", document, "/quantity/dimension");
            return null;
        }

        var components = new SortedDictionary<string, SemanticDimensionExponent>(StringComparer.Ordinal);
        foreach (var property in dimension.EnumerateObject())
        {
            var pointer = $"/quantity/dimension/{EscapePointer(property.Name)}";
            var number = ParseExactNumber(document, property.Value, pointer, diagnostics);
            if (number is null) continue;
            if (number.Kind == SemanticExactNumberKind.Integer && !string.Equals(number.Value, "0", StringComparison.Ordinal))
            {
                components[property.Name] = new SemanticDimensionExponent(number.Value!, "1");
            }
            else if (number.Kind == SemanticExactNumberKind.Rational && !string.Equals(number.Numerator, "0", StringComparison.Ordinal))
            {
                components[property.Name] = new SemanticDimensionExponent(number.Numerator!, number.Denominator!);
            }
            else
            {
                Add(diagnostics, "GENV2324", "Dimension exponents must be non-zero integers or reduced rational numbers.", document, pointer);
            }
        }

        if (components.Count == 0)
        {
            Add(diagnostics, "GENV2324", "Quantity dimension must contain at least one non-zero component.", document, "/quantity/dimension");
        }

        var compatible = ParseStringArray(quantity, "compatibleKinds").OrderBy(static item => item, StringComparer.Ordinal).ToArray();
        if (compatible.Distinct(StringComparer.Ordinal).Count() != compatible.Length)
            Add(diagnostics, "GENV2324", "Quantity compatible kinds must be unique.", document, "/quantity/compatibleKinds");
        if (kind is not null && compatible.Contains(kind, StringComparer.Ordinal))
            Add(diagnostics, "GENV2324", "A quantity kind is always compatible with itself and must not list itself explicitly.", document, "/quantity/compatibleKinds");
        return kind is null ? null : new SemanticQuantityContract(kind, components, compatible, document.Locations.Find("/quantity"));
    }

    private static SemanticTransform? ParseTransform(
        PortableDefinitionDocument document,
        JsonElement item,
        string pointer,
        ICollection<GenerationDiagnostic> diagnostics)
    {
        if (item.ValueKind != JsonValueKind.Object)
        {
            Add(diagnostics, "GENV2311", "A transform must be an object.", document, pointer);
            return null;
        }

        var name = RequiredString(document, item, "name", pointer, diagnostics);
        var target = RequiredString(document, item, "target", pointer, diagnostics);
        var kindText = RequiredString(document, item, "kind", pointer, diagnostics);
        if (name is null || target is null || kindText is null) return null;
        var kind = kindText switch
        {
            "scale" => SemanticTransformKind.Fixed,
            "affine" => SemanticTransformKind.Affine,
            "external" => SemanticTransformKind.External,
            _ => (SemanticTransformKind?)null,
        };
        if (kind is null)
        {
            Add(diagnostics, "GENV2311", $"Unsupported transform kind '{kindText}'.", document, $"{pointer}/kind");
            return null;
        }


        var allowed = kind == SemanticTransformKind.External
            ? new[] { "name", "target", "kind", "capability", "direction", "exactness", "contextRequired", "inverse", "composition", "domain", "range" }
            : kind == SemanticTransformKind.Affine
                ? new[] { "name", "target", "kind", "scale", "offset", "direction", "exactness", "overflow", "rounding", "inverse", "composition", "domain", "range" }
                : new[] { "name", "target", "kind", "scale", "direction", "exactness", "overflow", "rounding", "inverse", "composition", "domain", "range" };
        ValidateObjectProperties(document, item, allowed, pointer, "transform", "GENV2311", diagnostics);
        var direction = RequiredString(document, item, "direction", pointer, diagnostics);
        var exactness = RequiredString(document, item, "exactness", pointer, diagnostics);
        var inverse = RequiredString(document, item, "inverse", pointer, diagnostics);
        var composition = RequiredString(document, item, "composition", pointer, diagnostics);
        var overflow = kind == SemanticTransformKind.External ? "checked" : RequiredString(document, item, "overflow", pointer, diagnostics);
        var rounding = kind == SemanticTransformKind.External ? "none" : RequiredString(document, item, "rounding", pointer, diagnostics);
        if (direction is null || exactness is null || inverse is null || composition is null || overflow is null || rounding is null) return null;
        ValidateTransformVocabulary(document, pointer, direction, exactness, overflow, rounding, inverse, composition, diagnostics);

        return new SemanticTransform(
            name, target, kind.Value,
            kind is SemanticTransformKind.Fixed or SemanticTransformKind.Affine ? ParseRequiredExactNumber(document, item, "scale", pointer, diagnostics) : null,
            kind == SemanticTransformKind.Affine ? ParseRequiredExactNumber(document, item, "offset", pointer, diagnostics) : null,
            kind == SemanticTransformKind.External ? RequiredString(document, item, "capability", pointer, diagnostics) : null,
            direction, exactness, overflow, rounding, GetBoolean(item, "contextRequired"), inverse, composition,
            ParseInterval(document, item, "domain", pointer, diagnostics), ParseInterval(document, item, "range", pointer, diagnostics),
            document.Locations.Find(pointer));
    }

    private static void ValidateTransformVocabulary(
        PortableDefinitionDocument document,
        string pointer,
        string direction,
        string exactness,
        string overflow,
        string rounding,
        string inverse,
        string composition,
        ICollection<GenerationDiagnostic> diagnostics)
    {
        ValidateChoice(document, pointer, "direction", direction, new[] { "sourceToTarget", "targetToSource", "bidirectional" }, diagnostics);
        ValidateChoice(document, pointer, "exactness", exactness, new[] { "exact", "approximate", "contextual" }, diagnostics);
        ValidateChoice(document, pointer, "overflow", overflow, new[] { "checked", "saturating", "backendDefault" }, diagnostics);
        ValidateChoice(document, pointer, "rounding", rounding, new[] { "none", "toEven", "awayFromZero", "towardZero", "floor", "ceiling" }, diagnostics);
        ValidateChoice(document, pointer, "inverse", inverse, new[] { "forbidden", "allowed", "required" }, diagnostics);
        ValidateChoice(document, pointer, "composition", composition, new[] { "forbidden", "allowed" }, diagnostics);
    }

    private static void ValidateChoice(
        PortableDefinitionDocument document,
        string pointer,
        string name,
        string value,
        IReadOnlyList<string> allowed,
        ICollection<GenerationDiagnostic> diagnostics)
    {
        if (!allowed.Contains(value, StringComparer.Ordinal)) Add(diagnostics, "GENV2311", $"Unsupported transform {name} '{value}'.", document, $"{pointer}/{name}");
    }

    private static void ValidateObjectProperties(
        PortableDefinitionDocument document,
        JsonElement value,
        IReadOnlyCollection<string> allowed,
        string pointer,
        string subject,
        string diagnosticId,
        ICollection<GenerationDiagnostic> diagnostics)
    {
        foreach (var property in value.EnumerateObject())
        {
            if (!allowed.Contains(property.Name, StringComparer.Ordinal)) Add(diagnostics, diagnosticId, $"Unknown {subject} property '{property.Name}'.", document, $"{pointer}/{EscapePointer(property.Name)}");
        }
    }

    private static SemanticExactNumber? ParseRequiredExactNumber(
        PortableDefinitionDocument document,
        JsonElement owner,
        string name,
        string pointer,
        ICollection<GenerationDiagnostic> diagnostics)
    {
        if (!owner.TryGetProperty(name, out var value))
        {
            Add(diagnostics, "GENV2311", $"Transform requires '{name}'.", document, $"{pointer}/{name}");
            return null;
        }

        return ParseExactNumber(document, value, $"{pointer}/{name}", diagnostics);
    }

    private static SemanticNumericInterval? ParseInterval(
        PortableDefinitionDocument document,
        JsonElement owner,
        string name,
        string pointer,
        ICollection<GenerationDiagnostic> diagnostics)
    {
        if (!owner.TryGetProperty(name, out var interval)) return null;
        var intervalPointer = $"{pointer}/{name}";
        if (interval.ValueKind != JsonValueKind.Object)
        {
            Add(diagnostics, "GENV2312", $"Transform {name} must be an interval object.", document, intervalPointer);
            return null;
        }

        var minimum = interval.TryGetProperty("minimum", out var minimumValue)
            ? ParseExactNumber(document, minimumValue, $"{intervalPointer}/minimum", diagnostics)
            : null;
        var maximum = interval.TryGetProperty("maximum", out var maximumValue)
            ? ParseExactNumber(document, maximumValue, $"{intervalPointer}/maximum", diagnostics)
            : null;
        if (minimum is null && maximum is null)
        {
            Add(diagnostics, "GENV2312", $"Transform {name} requires a minimum or maximum.", document, intervalPointer);
            return null;
        }

        return new SemanticNumericInterval(
            minimum,
            maximum,
            !interval.TryGetProperty("minimumInclusive", out var minInclusive) || minInclusive.ValueKind == JsonValueKind.True,
            !interval.TryGetProperty("maximumInclusive", out var maxInclusive) || maxInclusive.ValueKind == JsonValueKind.True,
            document.Locations.Find(intervalPointer));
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
            OptionalInt32(encoding, "maximumLength"),
            GetString(encoding, "ordering", "definition"),
            GetString(encoding, "normalization", "none"),
            GetString(encoding, "jsonRepresentation", "scalar"));
    }

    private static void ValidateEncoding(
        PortableDefinitionDocument document,
        SemanticCompositeEncoding? encoding,
        ICollection<GenerationDiagnostic> diagnostics)
    {
        if (encoding is null) return;
        if (!string.Equals(encoding.Kind, "delimited", StringComparison.Ordinal))
            Add(diagnostics, "GENV2323", "Composite encoding kind must be 'delimited'.", document, "/encoding/kind");
        if (encoding.Delimiter.Length is < 1 or > 8)
            Add(diagnostics, "GENV2323", "Composite delimiter length must be between one and eight characters.", document, "/encoding/delimiter");
        if (encoding.Escape is not ("none" or "backslash" or "percent"))
            Add(diagnostics, "GENV2323", "Composite escape mode must be 'none', 'backslash', or 'percent'.", document, "/encoding/escape");
        if (string.Equals(encoding.Escape, "backslash", StringComparison.Ordinal) && encoding.Delimiter.Contains('\\'))
            Add(diagnostics, "GENV2323", "A backslash-escaped composite delimiter cannot contain a backslash.", document, "/encoding/delimiter");
        if (encoding.Version is not null && string.IsNullOrWhiteSpace(encoding.Version))
            Add(diagnostics, "GENV2323", "Composite encoding versions must be non-empty.", document, "/encoding/version");
        if (encoding.Version is not null && string.Equals(encoding.Escape, "none", StringComparison.Ordinal) && encoding.Version.IndexOf(encoding.Delimiter, StringComparison.Ordinal) >= 0)
            Add(diagnostics, "GENV2323", "An unescaped composite version cannot contain the delimiter.", document, "/encoding/version");
        if (!string.Equals(encoding.Ordering, "definition", StringComparison.Ordinal))
            Add(diagnostics, "GENV2323", "Composite ordering must be 'definition'.", document, "/encoding/ordering");
        if (encoding.Normalization is not ("none" or "trim"))
            Add(diagnostics, "GENV2323", "Composite normalization must be 'none' or 'trim'.", document, "/encoding/normalization");
        if (encoding.JsonRepresentation is not ("scalar" or "structured"))
            Add(diagnostics, "GENV2323", "Composite JSON representation must be 'scalar' or 'structured'.", document, "/encoding/jsonRepresentation");
        if (encoding.MaximumLength is <= 0)
            Add(diagnostics, "GENV2323", "Composite maximumLength must be positive.", document, "/encoding/maximumLength");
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
            && element.TryGetProperty("primitive", out var primitiveElement)
            && primitiveElement.ValueKind == JsonValueKind.String
            && TryParsePrimitive(primitiveElement.GetString()!, out var nullablePrimitive))
        {
            return new SemanticTypeReference(nullablePrimitive, null, GetBoolean(element, "nullable"));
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

    private static void ValidateCatalogStorage(
        PortableDefinitionDocument document,
        SemanticTypeReference? storage,
        ICollection<GenerationDiagnostic> diagnostics)
    {
        if (storage?.Primitive is not (SemanticPrimitiveKind.String
            or SemanticPrimitiveKind.Int8 or SemanticPrimitiveKind.Int16 or SemanticPrimitiveKind.Int32 or SemanticPrimitiveKind.Int64
            or SemanticPrimitiveKind.UInt8 or SemanticPrimitiveKind.UInt16 or SemanticPrimitiveKind.UInt32 or SemanticPrimitiveKind.UInt64))
        {
            Add(diagnostics, "GENV2320", "Catalog storage must be string or a bounded signed/unsigned integral semantic type.", document, "/storage");
        }
    }

    private static string? ParseCatalogIdentity(
        PortableDefinitionDocument document,
        JsonElement member,
        string pointer,
        SemanticTypeReference? storage,
        ICollection<GenerationDiagnostic> diagnostics)
    {
        if (!member.TryGetProperty("identity", out var identity))
        {
            Add(diagnostics, "GENV2302", "Catalog members require 'identity'.", document, $"{pointer}/identity");
            return null;
        }

        if (storage?.Primitive == SemanticPrimitiveKind.String)
        {
            if (identity.ValueKind == JsonValueKind.String && !string.IsNullOrEmpty(identity.GetString())) return identity.GetString();
        }
        else if (storage?.Primitive is SemanticPrimitiveKind primitive
            && TryValidateIntegral(identity, primitive, out var canonical))
        {
            return canonical;
        }

        Add(diagnostics, "GENV2320", "Catalog identity is incompatible with the declared storage type.", document, $"{pointer}/identity");
        return null;
    }

    private static bool TryValidateMetadataLiteral(JsonElement value, SemanticTypeReference type, out string canonical)
    {
        canonical = string.Empty;
        if (value.ValueKind == JsonValueKind.Null)
        {
            if (!type.Nullable) return false;
            canonical = "null";
            return true;
        }

        if (type.Primitive is not SemanticPrimitiveKind primitive || type.IsGenerated) return false;
        switch (primitive)
        {
            case SemanticPrimitiveKind.String when value.ValueKind == JsonValueKind.String:
                canonical = JsonSerializer.Serialize(value.GetString());
                return true;
            case SemanticPrimitiveKind.Boolean when value.ValueKind is JsonValueKind.True or JsonValueKind.False:
                canonical = value.GetBoolean() ? "true" : "false";
                return true;
            case SemanticPrimitiveKind.Int8:
            case SemanticPrimitiveKind.Int16:
            case SemanticPrimitiveKind.Int32:
            case SemanticPrimitiveKind.Int64:
            case SemanticPrimitiveKind.UInt8:
            case SemanticPrimitiveKind.UInt16:
            case SemanticPrimitiveKind.UInt32:
            case SemanticPrimitiveKind.UInt64:
                return TryValidateIntegral(value, primitive, out canonical);
            case SemanticPrimitiveKind.Decimal when value.ValueKind == JsonValueKind.Number:
                return TryCanonicalDecimal(value.GetRawText(), out canonical);
            case SemanticPrimitiveKind.Guid when value.ValueKind == JsonValueKind.String:
                if (!Guid.TryParseExact(value.GetString(), "D", out var guid)) return false;
                canonical = JsonSerializer.Serialize(guid.ToString("D", CultureInfo.InvariantCulture));
                return true;
            default:
                return false;
        }
    }

    private static bool TryValidateIntegral(JsonElement value, SemanticPrimitiveKind primitive, out string canonical)
    {
        canonical = string.Empty;
        if (value.ValueKind != JsonValueKind.Number) return false;
        var text = value.GetRawText();
        var valid = primitive switch
        {
            SemanticPrimitiveKind.Int8 => sbyte.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _),
            SemanticPrimitiveKind.Int16 => short.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _),
            SemanticPrimitiveKind.Int32 => int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _),
            SemanticPrimitiveKind.Int64 => long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _),
            SemanticPrimitiveKind.UInt8 => byte.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out _),
            SemanticPrimitiveKind.UInt16 => ushort.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out _),
            SemanticPrimitiveKind.UInt32 => uint.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out _),
            SemanticPrimitiveKind.UInt64 => ulong.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out _),
            _ => false,
        };
        if (!valid) return false;
        canonical = BigInteger.Parse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);
        return true;
    }

    private static bool TryCanonicalDecimal(string value, out string canonical)
    {
        canonical = string.Empty;
        var exponentIndex = value.IndexOfAny(new[] { 'e', 'E' });
        var significand = exponentIndex < 0 ? value : value.Substring(0, exponentIndex);
        var exponentText = exponentIndex < 0 ? "0" : value.Substring(exponentIndex + 1);
        if (!int.TryParse(exponentText, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var exponent)) return false;
        var negative = significand.StartsWith("-", StringComparison.Ordinal);
        if (negative) significand = significand.Substring(1);
        var point = significand.IndexOf('.');
        var fractionalDigits = point < 0 ? 0 : significand.Length - point - 1;
        var digits = point < 0 ? significand : significand.Remove(point, 1);
        if (digits.Length == 0 || digits.Any(static character => character is < '0' or > '9')) return false;
        var scale = (long)fractionalDigits - exponent;
        if (scale < 0)
        {
            if (digits.Length - scale > 1_000_000) return false;
            digits += new string('0', checked((int)-scale));
            scale = 0;
        }

        digits = digits.TrimStart('0');
        if (digits.Length == 0) { canonical = "0"; return true; }
        while (scale > 0 && digits.EndsWith("0", StringComparison.Ordinal))
        {
            digits = digits.Substring(0, digits.Length - 1);
            scale--;
        }

        if (scale > 0)
        {
            if (scale > 1_000_000) return false;
            digits = digits.PadLeft(checked((int)scale + 1), '0');
            digits = digits.Insert(digits.Length - checked((int)scale), ".");
        }

        canonical = negative ? "-" + digits : digits;
        return true;
    }

    private static string DescribeType(SemanticTypeReference type)
    {
        var value = type.Primitive?.ToString() ?? type.DefinitionId ?? "unknown";
        return type.Nullable ? value + "?" : value;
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
            foreach (var alias in member.ParseAliases) AddToken(alias.Value, member.Name, alias.Source);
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
            else if (!member.Deprecated)
            {
                Add(diagnostics, "GENV2305", "A replacement link is valid only on a deprecated catalog member.", document, $"/values/{EscapePointer(member.Name)}/replacedBy");
            }
        }

        foreach (var start in members.Where(static item => item.ReplacedBy is not null))
        {
            var visited = new HashSet<string>(StringComparer.Ordinal) { start.Identity };
            var current = start;
            while (current.ReplacedBy is not null && identities.Contains(current.ReplacedBy))
            {
                if (!visited.Add(current.ReplacedBy))
                {
                    Add(diagnostics, "GENV2305", $"Replacement chain for '{start.Name}' contains a cycle.", document, $"/values/{EscapePointer(start.Name)}/replacedBy");
                    break;
                }
                current = members.Single(item => string.Equals(item.Identity, current.ReplacedBy, StringComparison.Ordinal));
            }
        }
    }

    private static void ValidateCatalogResolution(
        PortableDefinitionDocument document,
        IReadOnlyList<SemanticCatalogMember> members,
        SemanticParsingPolicy parsing,
        ICollection<GenerationDiagnostic> diagnostics)
    {
        var unknown = members.Where(static item => item.Unknown).ToArray();
        if (unknown.Length > 1)
        {
            diagnostics.Add(new GenerationDiagnostic("GENV2322", GenerationDiagnosticSeverity.Error,
                "A catalog may declare at most one explicit unknown member.", unknown[1].Source, new[] { unknown[0].Source }));
        }

        var historical = new Dictionary<string, (string Member, SourceLocation Source)>(StringComparer.Ordinal);
        foreach (var member in members)
        {
            Seed(member.Identity, member.Name, member.IdentitySource);
            foreach (var alias in member.ParseAliases) Seed(alias.Value, member.Name, alias.Source);
        }
        foreach (var member in members)
        {
            foreach (var alias in member.HistoricalIdentities) AddHistorical(alias.Value, member.Name, alias.Source);
        }

        var authorities = new Dictionary<string, (string Member, SourceLocation Source)>(StringComparer.Ordinal);
        foreach (var member in members)
        {
            for (var index = 0; index < member.AuthorityIdentities.Count; index++)
            {
                var identity = member.AuthorityIdentities[index];
                var key = string.Join("\u001f", identity.Authority, identity.Scheme, identity.Instance ?? string.Empty, identity.Value);
                var source = identity.Source;
                if (authorities.TryGetValue(key, out var previous))
                    diagnostics.Add(new GenerationDiagnostic("GENV2321", GenerationDiagnosticSeverity.Error,
                        $"Authority identity '{identity.Authority}/{identity.Scheme}/{identity.Value}' is duplicated or ambiguous.", source, new[] { previous.Source }));
                else authorities[key] = (member.Name, source);
            }
        }

        void AddHistorical(string token, string memberName, SourceLocation source)
        {
            var normalized = parsing.Trim ? token.Trim() : token;
            if (string.Equals(parsing.Comparison, "ordinalIgnoreCase", StringComparison.Ordinal)) normalized = normalized.ToUpperInvariant();
            if (historical.TryGetValue(normalized, out var previous))
                diagnostics.Add(new GenerationDiagnostic("GENV2321", GenerationDiagnosticSeverity.Error,
                    $"Historical identity '{token}' is duplicated or ambiguous with member '{previous.Member}'.", source, new[] { previous.Source }));
            else historical[normalized] = (memberName, source);
        }

        void Seed(string token, string memberName, SourceLocation source)
        {
            var normalized = parsing.Trim ? token.Trim() : token;
            if (string.Equals(parsing.Comparison, "ordinalIgnoreCase", StringComparison.Ordinal)) normalized = normalized.ToUpperInvariant();
            if (!historical.ContainsKey(normalized)) historical.Add(normalized, (memberName, source));
        }
    }

    private static bool TryNonEmpty(JsonElement element, string propertyName, out string value)
    {
        if (element.TryGetProperty(propertyName, out var property)
            && property.ValueKind == JsonValueKind.String
            && !string.IsNullOrEmpty(property.GetString()))
        {
            value = property.GetString()!;
            return true;
        }
        value = string.Empty;
        return false;
    }

    private static void ValidateTransforms(
        PortableDefinitionDocument document,
        IReadOnlyList<SemanticTransform> transforms,
        ICollection<GenerationDiagnostic> diagnostics)
    {
        foreach (var group in transforms.GroupBy(static item => item.Name, StringComparer.Ordinal).Where(static item => item.Count() > 1))
        {
            var ordered = group.ToArray();
            diagnostics.Add(new GenerationDiagnostic(
                "GENV2314",
                GenerationDiagnosticSeverity.Error,
                $"Transform name '{group.Key}' is declared more than once.",
                ordered[0].Source,
                ordered.Skip(1).Select(static item => item.Source).ToArray()));
        }

        foreach (var transform in transforms)
        {
            var pointer = transform.Source.Pointer;
            var capability = transform.Kind switch
            {
                SemanticTransformKind.Fixed => "transforms.fixed",
                SemanticTransformKind.Affine => "transforms.affine",
                SemanticTransformKind.External => "transforms.external",
                _ => throw new ArgumentOutOfRangeException(nameof(transforms)),
            };
            if (!document.Capabilities.IsEnabled(capability))
            {
                Add(diagnostics, "GENV2315", $"Transform '{transform.Name}' requires capability override '{capability}: true'.", document, pointer);
            }

            if (transform.Kind is SemanticTransformKind.Fixed or SemanticTransformKind.Affine)
            {
                if (transform.Scale is null || IsExactZero(transform.Scale))
                {
                    Add(diagnostics, "GENV2316", $"Transform '{transform.Name}' requires a nonzero scale.", document, $"{pointer}/scale");
                }

                if (string.Equals(transform.Exactness, "exact", StringComparison.Ordinal)
                    && new[] { transform.Scale, transform.Offset }.Where(static item => item is not null).Any(static item => item!.Kind == SemanticExactNumberKind.Approximate))
                {
                    Add(diagnostics, "GENV2316", $"Exact transform '{transform.Name}' cannot use approximate coefficients.", document, pointer);
                }
            }

            if (transform.Kind == SemanticTransformKind.External
                && (!transform.ContextRequired || !string.Equals(transform.Exactness, "contextual", StringComparison.Ordinal)))
            {
                Add(diagnostics, "GENV2316", $"External transform '{transform.Name}' must be contextual and context-required.", document, pointer);
            }

            if (string.Equals(transform.Direction, "bidirectional", StringComparison.Ordinal)
                && string.Equals(transform.Inverse, "forbidden", StringComparison.Ordinal))
            {
                Add(diagnostics, "GENV2316", $"Bidirectional transform '{transform.Name}' cannot forbid its inverse.", document, $"{pointer}/inverse");
            }

            ValidateInterval(document, transform.Domain, $"{pointer}/domain", diagnostics);
            ValidateInterval(document, transform.Range, $"{pointer}/range", diagnostics);
        }
    }

    private static void ValidateInterval(
        PortableDefinitionDocument document,
        SemanticNumericInterval? interval,
        string pointer,
        ICollection<GenerationDiagnostic> diagnostics)
    {
        if (interval?.Minimum is null || interval.Maximum is null) return;
        if (!TryCompareExact(interval.Minimum, interval.Maximum, out var comparison))
        {
            Add(diagnostics, "GENV2312", "Approximate interval endpoints cannot establish a deterministic ordering.", document, pointer);
            return;
        }

        if (comparison > 0 || (comparison == 0 && (!interval.MinimumInclusive || !interval.MaximumInclusive)))
        {
            Add(diagnostics, "GENV2312", "Numeric interval is empty or has its minimum above its maximum.", document, pointer);
        }
    }

    private static bool IsExactZero(SemanticExactNumber number) =>
        TryToRational(number, out var numerator, out _) && numerator.IsZero;

    private static bool TryCompareExact(SemanticExactNumber left, SemanticExactNumber right, out int comparison)
    {
        if (TryToRational(left, out var leftNumerator, out var leftDenominator)
            && TryToRational(right, out var rightNumerator, out var rightDenominator))
        {
            comparison = (leftNumerator * rightDenominator).CompareTo(rightNumerator * leftDenominator);
            return true;
        }

        comparison = 0;
        return false;
    }

    private static bool TryToRational(SemanticExactNumber number, out BigInteger numerator, out BigInteger denominator)
    {
        denominator = BigInteger.One;
        switch (number.Kind)
        {
            case SemanticExactNumberKind.Integer:
                return BigInteger.TryParse(number.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out numerator);
            case SemanticExactNumberKind.Decimal:
                if (!BigInteger.TryParse(number.Coefficient, NumberStyles.Integer, CultureInfo.InvariantCulture, out numerator) || number.Scale is null) return false;
                denominator = BigInteger.Pow(10, number.Scale.Value);
                return true;
            case SemanticExactNumberKind.Rational:
                return BigInteger.TryParse(number.Numerator, NumberStyles.Integer, CultureInfo.InvariantCulture, out numerator)
                    && BigInteger.TryParse(number.Denominator, NumberStyles.None, CultureInfo.InvariantCulture, out denominator);
            default:
                numerator = BigInteger.Zero;
                return false;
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
            if (part.Type.Nullable)
            {
                Add(diagnostics, "GENV2323", "Composite nullability is expressed by 'optional'; nullable part types are ambiguous.", document, $"{part.Source.Pointer}/type");
            }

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

            foreach (var transform in definition.Transforms)
            {
                if (!ids.Contains(transform.TargetDefinitionId))
                {
                    diagnostics.Add(new GenerationDiagnostic(
                        "GENV2317",
                        GenerationDiagnosticSeverity.Error,
                        $"Transform target '{transform.TargetDefinitionId}' does not resolve to a definition in this compilation.",
                        definition.Locations.Find($"{transform.Source.Pointer}/target")));
                    continue;
                }

                var target = materialized.Single(item => string.Equals(item.Id, transform.TargetDefinitionId, StringComparison.Ordinal));
                if (target.Family != PortableDefinitionFamily.Atomic || !IsNumeric(target.Storage) || !IsNumeric(definition.Storage))
                {
                    diagnostics.Add(new GenerationDiagnostic(
                        "GENV2318",
                        GenerationDiagnosticSeverity.Error,
                        $"Transform '{transform.Name}' requires numeric atomic source and target definitions.",
                        transform.Source,
                        new[] { target.Locations.Find("/storage") }));
                }
                else if (transform.Kind is SemanticTransformKind.Fixed or SemanticTransformKind.Affine)
                {
                    ValidateQuantityTransform(definition, target, transform, diagnostics);
                }
            }
        }
    }

    private static void ValidateQuantityTransform(
        SemanticIrDefinition source,
        SemanticIrDefinition target,
        SemanticTransform transform,
        ICollection<GenerationDiagnostic> diagnostics)
    {
        if (source.Quantity is null && target.Quantity is null) return;
        if (source.Quantity is null || target.Quantity is null)
        {
            diagnostics.Add(new GenerationDiagnostic(
                "GENV2325",
                GenerationDiagnosticSeverity.Error,
                $"Transform '{transform.Name}' cannot mix quantity-aware and quantity-unaware definitions.",
                transform.Source,
                new[] { target.Locations.Find("/quantity") }));
            return;
        }

        if (!DimensionsEqual(source.Quantity.Dimension, target.Quantity.Dimension))
        {
            diagnostics.Add(new GenerationDiagnostic(
                "GENV2325",
                GenerationDiagnosticSeverity.Error,
                $"Transform '{transform.Name}' requires identical source and target dimensions.",
                transform.Source,
                new[] { target.Quantity.Source }));
            return;
        }

        var forward = string.Equals(source.Quantity.Kind, target.Quantity.Kind, StringComparison.Ordinal)
            || source.Quantity.CompatibleKinds.Contains(target.Quantity.Kind, StringComparer.Ordinal);
        var reverse = string.Equals(source.Quantity.Kind, target.Quantity.Kind, StringComparison.Ordinal)
            || target.Quantity.CompatibleKinds.Contains(source.Quantity.Kind, StringComparer.Ordinal);
        var permitted = transform.Direction switch
        {
            "sourceToTarget" => forward,
            "targetToSource" => reverse,
            "bidirectional" => forward && reverse,
            _ => false,
        };
        if (!permitted)
        {
            diagnostics.Add(new GenerationDiagnostic(
                "GENV2325",
                GenerationDiagnosticSeverity.Error,
                $"Transform '{transform.Name}' is not permitted between quantity kinds '{source.Quantity.Kind}' and '{target.Quantity.Kind}' for direction '{transform.Direction}'.",
                transform.Source,
                new[] { target.Quantity.Source }));
        }
    }

    private static bool DimensionsEqual(
        IReadOnlyDictionary<string, SemanticDimensionExponent> left,
        IReadOnlyDictionary<string, SemanticDimensionExponent> right) =>
        left.Count == right.Count && left.All(item => right.TryGetValue(item.Key, out var value) && item.Value == value);

    private static bool IsNumeric(SemanticTypeReference? type) => type?.Primitive is SemanticPrimitiveKind.Int8
        or SemanticPrimitiveKind.Int16
        or SemanticPrimitiveKind.Int32
        or SemanticPrimitiveKind.Int64
        or SemanticPrimitiveKind.UInt8
        or SemanticPrimitiveKind.UInt16
        or SemanticPrimitiveKind.UInt32
        or SemanticPrimitiveKind.UInt64
        or SemanticPrimitiveKind.Decimal
        or SemanticPrimitiveKind.BigInteger
        or SemanticPrimitiveKind.Rational;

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
