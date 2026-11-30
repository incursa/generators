namespace Incursa.Generators.Engine;

using System.Text.Json;

public static class CapabilityProfileResolver
{
    public const string CurrentVersion = "2.0";

    private static readonly IReadOnlyDictionary<string, SettingDefinition> Definitions =
        new Dictionary<string, SettingDefinition>(StringComparer.Ordinal)
        {
            ["validation"] = SettingDefinition.Boolean,
            ["normalization"] = SettingDefinition.Boolean,
            ["factories.create"] = SettingDefinition.Boolean,
            ["factories.tryCreate"] = SettingDefinition.Boolean,
            ["parsing.parse"] = SettingDefinition.Boolean,
            ["parsing.tryParse"] = SettingDefinition.Boolean,
            ["formatting.canonical"] = SettingDefinition.Boolean,
            ["formatting.span"] = SettingDefinition.Boolean,
            ["conversions.fromStorage"] = SettingDefinition.Enum("none", "explicit", "implicit"),
            ["conversions.toStorage"] = SettingDefinition.Enum("none", "explicit", "implicit"),
            ["operators.equality"] = SettingDefinition.Boolean,
            ["operators.ordering"] = SettingDefinition.Boolean,
            ["operators.arithmetic"] = SettingDefinition.Boolean,
            ["operators.checkedArithmetic"] = SettingDefinition.Boolean,
            ["operators.genericMath"] = SettingDefinition.Boolean,
            ["serialization.scalar"] = SettingDefinition.Boolean,
            ["serialization.propertyNames"] = SettingDefinition.Boolean,
            ["integrations.typeConverter"] = SettingDefinition.Boolean,
            ["integrations.json"] = SettingDefinition.Boolean,
            ["integrations.entityFramework"] = SettingDefinition.Boolean,
            ["numeric.fidelity"] = SettingDefinition.Enum("storage", "exact", "approximate"),
            ["numeric.overflow"] = SettingDefinition.Enum("checked", "saturating", "backendDefault"),
            ["numeric.rounding"] = SettingDefinition.Enum("none", "toEven", "awayFromZero", "towardZero", "floor", "ceiling"),
            ["transforms.fixed"] = SettingDefinition.Boolean,
            ["transforms.affine"] = SettingDefinition.Boolean,
            ["transforms.external"] = SettingDefinition.Boolean,
            ["metadata.authorityIdentities"] = SettingDefinition.Boolean,
            ["metadata.deprecationHistory"] = SettingDefinition.Boolean,
            ["metadata.provenance"] = SettingDefinition.Boolean,
            ["catalog.matching"] = SettingDefinition.Boolean,
            ["catalog.search"] = SettingDefinition.Boolean,
            ["catalog.history"] = SettingDefinition.Boolean,
        };

    public static ResolvedCapabilityProfile? Resolve(
        JsonElement definition,
        PortableDefinitionFamily family,
        SourceLocation source,
        ICollection<GenerationDiagnostic> diagnostics,
        SourceMap? locations = null)
    {
        if (diagnostics is null) throw new ArgumentNullException(nameof(diagnostics));
        var initialErrorCount = diagnostics.Count(static item => item.Severity == GenerationDiagnosticSeverity.Error);
        if (definition.TryGetProperty("profiles", out _))
        {
            Add(diagnostics, "GENV2209", "Unversioned 'profiles' are not supported. Select one versioned 'capabilityProfile'.", source, "/profiles", locations);
        }

        var expectedName = family switch
        {
            PortableDefinitionFamily.Catalog => "catalog.standard",
            PortableDefinitionFamily.Atomic => "atomic.standard",
            PortableDefinitionFamily.Composite => "composite.standard",
            _ => throw new ArgumentOutOfRangeException(nameof(family)),
        };
        if (!TryReadSelection(definition, expectedName, source, diagnostics, locations, out var name, out var version, out var overrides)) return null;

        if (!string.Equals(name, expectedName, StringComparison.Ordinal))
        {
            Add(diagnostics, "GENV2202", $"Capability profile '{name}' does not apply to {family.ToString().ToLowerInvariant()} definitions. Expected '{expectedName}'.", source, "/capabilityProfile/name", locations);
        }

        if (!string.Equals(version, CurrentVersion, StringComparison.Ordinal))
        {
            Add(diagnostics, "GENV2203", $"Unsupported capability profile version '{version}'. Expected '{CurrentVersion}'.", source, "/capabilityProfile/version", locations);
        }

        var settings = CreateDefaults(definition, family);
        if (overrides.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in overrides.EnumerateObject())
            {
                var pointer = $"/capabilityProfile/overrides/{EscapePointer(property.Name)}";
                if (!Definitions.TryGetValue(property.Name, out var setting))
                {
                    Add(diagnostics, "GENV2204", $"Unknown capability override '{property.Name}'.", source, pointer, locations);
                    continue;
                }

                var value = setting.Read(property.Value);
                if (value is null)
                {
                    Add(diagnostics, "GENV2205", $"Capability override '{property.Name}' has an incompatible value.", source, pointer, locations);
                    continue;
                }

                settings[property.Name] = value;
            }
        }

        ValidateCombinations(definition, family, settings, source, diagnostics, locations);
        return diagnostics.Count(static item => item.Severity == GenerationDiagnosticSeverity.Error) != initialErrorCount
            ? null
            : new ResolvedCapabilityProfile(name, version, family, settings);
    }

    private static bool TryReadSelection(
        JsonElement definition,
        string defaultName,
        SourceLocation source,
        ICollection<GenerationDiagnostic> diagnostics,
        SourceMap? locations,
        out string name,
        out string version,
        out JsonElement overrides)
    {
        name = defaultName;
        version = CurrentVersion;
        overrides = default;
        if (!definition.TryGetProperty("capabilityProfile", out var selection)) return true;
        if (selection.ValueKind != JsonValueKind.Object)
        {
            Add(diagnostics, "GENV2201", "'capabilityProfile' must be an object.", source, "/capabilityProfile", locations);
            return false;
        }

        if (!TryRequiredString(selection, "name", source, diagnostics, locations, out name)
            | !TryRequiredString(selection, "version", source, diagnostics, locations, out version)) return false;
        if (!selection.TryGetProperty("overrides", out overrides) || overrides.ValueKind == JsonValueKind.Object) return true;
        Add(diagnostics, "GENV2201", "'capabilityProfile.overrides' must be an object.", source, "/capabilityProfile/overrides", locations);
        return false;
    }

    private static SortedDictionary<string, string> CreateDefaults(JsonElement definition, PortableDefinitionFamily family)
    {
        var values = Definitions.ToDictionary(
            static item => item.Key,
            static item => item.Value.DefaultValue,
            StringComparer.Ordinal);
        values["validation"] = "true";
        values["normalization"] = "true";
        values["parsing.parse"] = "true";
        values["parsing.tryParse"] = "true";
        values["formatting.canonical"] = "true";
        values["operators.equality"] = "true";
        values["operators.ordering"] = "true";
        values["serialization.scalar"] = "true";
        values["serialization.propertyNames"] = "true";
        values["integrations.json"] = "true";
        values["numeric.overflow"] = family == PortableDefinitionFamily.Atomic && HasNumericStorage(definition)
            ? "checked"
            : "backendDefault";

        if (family != PortableDefinitionFamily.Catalog)
        {
            values["factories.create"] = "true";
            values["factories.tryCreate"] = "true";
        }

        if (family == PortableDefinitionFamily.Atomic)
        {
            values["conversions.fromStorage"] = "explicit";
            values["conversions.toStorage"] = "explicit";
        }

        if (family == PortableDefinitionFamily.Catalog)
        {
            values["metadata.authorityIdentities"] = "true";
            values["metadata.deprecationHistory"] = "true";
            values["metadata.provenance"] = "true";
            values["catalog.matching"] = "true";
            values["catalog.search"] = "true";
            values["catalog.history"] = "true";
        }

        return new SortedDictionary<string, string>(values, StringComparer.Ordinal);
    }

    private static void ValidateCombinations(
        JsonElement definition,
        PortableDefinitionFamily family,
        IReadOnlyDictionary<string, string> settings,
        SourceLocation source,
        ICollection<GenerationDiagnostic> diagnostics,
        SourceMap? locations)
    {
        Require(settings, "factories.tryCreate", "factories.create", diagnostics, source, locations);
        Require(settings, "parsing.tryParse", "parsing.parse", diagnostics, source, locations);
        Require(settings, "formatting.span", "formatting.canonical", diagnostics, source, locations);
        Require(settings, "serialization.propertyNames", "serialization.scalar", diagnostics, source, locations);
        Require(settings, "serialization.propertyNames", "formatting.canonical", diagnostics, source, locations);
        Require(settings, "operators.checkedArithmetic", "operators.arithmetic", diagnostics, source, locations);
        Require(settings, "operators.genericMath", "operators.arithmetic", diagnostics, source, locations);
        Require(settings, "integrations.entityFramework", "serialization.scalar", diagnostics, source, locations);

        var numericRequested = IsTrue(settings, "operators.arithmetic")
            || IsTrue(settings, "operators.checkedArithmetic")
            || IsTrue(settings, "operators.genericMath")
            || IsTrue(settings, "transforms.fixed")
            || IsTrue(settings, "transforms.affine")
            || IsTrue(settings, "transforms.external")
            || !string.Equals(settings["numeric.fidelity"], "storage", StringComparison.Ordinal)
            || !string.Equals(settings["numeric.overflow"], "backendDefault", StringComparison.Ordinal)
            || !string.Equals(settings["numeric.rounding"], "none", StringComparison.Ordinal);
        if (numericRequested && (family != PortableDefinitionFamily.Atomic || !HasNumericStorage(definition)))
        {
            Add(diagnostics, "GENV2207", "Numeric, arithmetic, generic-math, rounding, and transform capabilities require an atomic definition with numeric storage.", source, "/capabilityProfile/overrides", locations);
        }

        if (family != PortableDefinitionFamily.Catalog
            && (IsTrue(settings, "metadata.authorityIdentities") || IsTrue(settings, "metadata.deprecationHistory")
                || IsTrue(settings, "catalog.matching") || IsTrue(settings, "catalog.search") || IsTrue(settings, "catalog.history")))
        {
            Add(diagnostics, "GENV2208", "Authority identity, history, matching, and search capabilities apply only to catalog definitions.", source, "/capabilityProfile/overrides", locations);
        }
    }

    private static void Require(
        IReadOnlyDictionary<string, string> settings,
        string capability,
        string prerequisite,
        ICollection<GenerationDiagnostic> diagnostics,
        SourceLocation source,
        SourceMap? locations)
    {
        if (IsTrue(settings, capability) && !IsTrue(settings, prerequisite))
        {
            Add(diagnostics, "GENV2206", $"Capability '{capability}' requires '{prerequisite}'.", source, $"/capabilityProfile/overrides/{EscapePointer(capability)}", locations);
        }
    }

    private static bool HasNumericStorage(JsonElement definition)
    {
        if (!definition.TryGetProperty("storage", out var storage) || storage.ValueKind != JsonValueKind.String) return false;
        return storage.GetString() is "int8" or "int16" or "int32" or "int64"
            or "uint8" or "uint16" or "uint32" or "uint64"
            or "decimal" or "bigInteger" or "rational";
    }

    private static bool IsTrue(IReadOnlyDictionary<string, string> settings, string key) =>
        string.Equals(settings[key], "true", StringComparison.Ordinal);

    private static bool TryRequiredString(
        JsonElement element,
        string propertyName,
        SourceLocation source,
        ICollection<GenerationDiagnostic> diagnostics,
        SourceMap? locations,
        out string value)
    {
        if (element.TryGetProperty(propertyName, out var property)
            && property.ValueKind == JsonValueKind.String
            && !string.IsNullOrWhiteSpace(property.GetString()))
        {
            value = property.GetString()!;
            return true;
        }

        value = string.Empty;
        Add(diagnostics, "GENV2201", $"'capabilityProfile.{propertyName}' must be a non-empty string.", source, $"/capabilityProfile/{propertyName}", locations);
        return false;
    }

    private static void Add(
        ICollection<GenerationDiagnostic> diagnostics,
        string id,
        string message,
        SourceLocation source,
        string pointer,
        SourceMap? locations = null) => diagnostics.Add(new GenerationDiagnostic(id, GenerationDiagnosticSeverity.Error, message, locations?.Find(pointer) ?? source with { Pointer = pointer }));

    private static string EscapePointer(string value) => value.Replace("~", "~0").Replace("/", "~1");

    private sealed class SettingDefinition
    {
        private readonly string[] allowedValues;

        private SettingDefinition(string defaultValue, params string[] allowedValues)
        {
            DefaultValue = defaultValue;
            this.allowedValues = allowedValues;
        }

        public static SettingDefinition Boolean { get; } = new("false", "true", "false");

        public string DefaultValue { get; }

        public static SettingDefinition Enum(params string[] values) => new(values[0], values);

        public string? Read(JsonElement value)
        {
            var normalized = value.ValueKind switch
            {
                JsonValueKind.True => "true",
                JsonValueKind.False => "false",
                JsonValueKind.String => value.GetString(),
                _ => null,
            };
            return normalized is not null && allowedValues.Contains(normalized, StringComparer.Ordinal) ? normalized : null;
        }
    }
}
