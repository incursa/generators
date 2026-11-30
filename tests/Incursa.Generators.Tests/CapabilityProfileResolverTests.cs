namespace Incursa.Generators.Tests;

using Incursa.Generators.Engine;
using Shouldly;

public sealed class CapabilityProfileResolverTests
{
    [Theory]
    [InlineData("catalog", "catalog.standard", "none")]
    [InlineData("atomic", "atomic.standard", "explicit")]
    [InlineData("composite", "composite.standard", "none")]
    public void Standard_profiles_have_stable_safe_defaults(string family, string profileName, string conversion)
    {
        var document = Parse(family, ProfileDefinition(family)).Document.ShouldNotBeNull();

        document.Capabilities.Name.ShouldBe(profileName);
        document.Capabilities.Version.ShouldBe("2.0");
        document.Capabilities.IsEnabled("validation").ShouldBeTrue();
        document.Capabilities.IsEnabled("normalization").ShouldBeTrue();
        document.Capabilities.IsEnabled("parsing.parse").ShouldBeTrue();
        document.Capabilities.IsEnabled("parsing.tryParse").ShouldBeTrue();
        document.Capabilities.IsEnabled("formatting.canonical").ShouldBeTrue();
        document.Capabilities.IsEnabled("serialization.scalar").ShouldBeTrue();
        document.Capabilities.IsEnabled("serialization.propertyNames").ShouldBeTrue();
        document.Capabilities.TryGet("conversions.fromStorage", out var fromStorage).ShouldBeTrue();
        fromStorage.ShouldBe(conversion);
        document.Capabilities.TryGet("conversions.toStorage", out var toStorage).ShouldBeTrue();
        toStorage.ShouldBe(conversion);
        document.Capabilities.IsEnabled("operators.arithmetic").ShouldBeFalse();
        document.Capabilities.IsEnabled("operators.genericMath").ShouldBeFalse();
    }

    [Fact]
    public void Resolved_profile_matrix_is_canonical_and_deterministic()
    {
        var profiles = new[] { "catalog", "atomic", "composite" }
            .Select(family => Parse(family, ProfileDefinition(family)).Document!.Capabilities.ToCanonicalJson())
            .ToArray();

        string.Join("\n", profiles).ShouldBe(
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "SchemaV2", "capability-profile-matrix.snapshot.json"))
                .Replace("\r\n", "\n", StringComparison.Ordinal)
                .TrimEnd());
    }

    [Fact]
    public void Numeric_atomic_profile_accepts_deliberate_exact_checked_capabilities()
    {
        var json = """
            {
              "schemaVersion": "2.0",
              "family": "atomic",
              "id": "Example.Amount",
              "storage": "decimal",
              "capabilityProfile": {
                "name": "atomic.standard",
                "version": "2.0",
                "overrides": {
                  "operators.arithmetic": true,
                  "operators.checkedArithmetic": true,
                  "operators.genericMath": true,
                  "numeric.fidelity": "exact",
                  "numeric.rounding": "toEven",
                  "transforms.fixed": true
                }
              }
            }
            """;

        var result = Parse("atomic", json);

        result.Diagnostics.ShouldBeEmpty();
        result.Document!.Capabilities.IsEnabled("operators.genericMath").ShouldBeTrue();
        result.Document.Capabilities.TryGet("numeric.fidelity", out var fidelity).ShouldBeTrue();
        fidelity.ShouldBe("exact");
        result.Document.Capabilities.TryGet("numeric.overflow", out var overflow).ShouldBeTrue();
        overflow.ShouldBe("checked");
    }

    [Theory]
    [InlineData("{ \"operators.genericMath\": true }", "GENV2206", "/capabilityProfile/overrides/operators.genericMath")]
    [InlineData("{ \"serialization.scalar\": false }", "GENV2206", "/capabilityProfile/overrides/serialization.propertyNames")]
    [InlineData("{ \"unknown\": true }", "GENV2204", "/capabilityProfile/overrides/unknown")]
    [InlineData("{ \"operators.arithmetic\": true }", "GENV2207", "/capabilityProfile/overrides")]
    [InlineData("{ \"numeric.overflow\": \"saturating\" }", "GENV2207", "/capabilityProfile/overrides")]
    public void Unsupported_combinations_and_unknown_overrides_are_source_addressable(string overrides, string diagnosticId, string pointer)
    {
        var json = $$"""
            {
              "schemaVersion": "2.0",
              "family": "atomic",
              "id": "Example.Text",
              "storage": "string",
              "capabilityProfile": {
                "name": "atomic.standard",
                "version": "2.0",
                "overrides": {{overrides}}
              }
            }
            """;

        var result = Parse("atomic", json);

        result.Document.ShouldBeNull();
        var diagnostic = result.Diagnostics.Single(item => string.Equals(item.Id, diagnosticId, StringComparison.Ordinal));
        diagnostic.Location.ShouldNotBeNull().Pointer.ShouldBe(pointer);
    }

    [Fact]
    public void Profile_must_match_the_definition_family_and_version()
    {
        var json = """
            {
              "schemaVersion": "2.0",
              "family": "catalog",
              "id": "Example.Code",
              "capabilityProfile": { "name": "atomic.standard", "version": "3.0" },
              "values": { "A": { "identity": "A" } }
            }
            """;

        var result = Parse("catalog", json);

        result.Diagnostics.Single(item => string.Equals(item.Id, "GENV2202", StringComparison.Ordinal)).Location.ShouldNotBeNull().Pointer.ShouldBe("/capabilityProfile/name");
        result.Diagnostics.Single(item => string.Equals(item.Id, "GENV2203", StringComparison.Ordinal)).Location.ShouldNotBeNull().Pointer.ShouldBe("/capabilityProfile/version");
    }

    [Fact]
    public void Provisional_unversioned_profiles_are_rejected_instead_of_reinterpreted()
    {
        var json = """
            {
              "schemaVersion": "2.0",
              "family": "atomic",
              "id": "Example.Value",
              "storage": "string",
              "profiles": ["legacy"]
            }
            """;

        var result = Parse("atomic", json);

        result.Document.ShouldBeNull();
        result.Diagnostics.Single(item => string.Equals(item.Id, "GENV2209", StringComparison.Ordinal))
            .Location.ShouldNotBeNull().Pointer.ShouldBe("/profiles");
    }

    [Fact]
    public void Csharp_and_json_frontends_resolve_the_same_profile_contract()
    {
        var json = ProfileDefinition("atomic");
        var external = Parse("atomic", json).Document.ShouldNotBeNull();
        using var parsed = System.Text.Json.JsonDocument.Parse(json);
        var diagnostics = new List<GenerationDiagnostic>();
        var csharp = PortableJsonDefinitionFrontend.NormalizePortableDocument(
            parsed.RootElement,
            AuthoringFrontendKind.CSharp,
            new SourceLocation("Example.cs"),
            diagnostics).ShouldNotBeNull();

        diagnostics.ShouldBeEmpty();
        csharp.Capabilities.ShouldBe(external.Capabilities);
        csharp.CanonicalSemanticJson.ShouldBe(external.CanonicalSemanticJson);
    }

    private static string ProfileDefinition(string family) => family switch
    {
        "catalog" => "{\"schemaVersion\":\"2.0\",\"family\":\"catalog\",\"id\":\"Example.Code\",\"values\":{\"A\":{\"identity\":\"A\"}}}",
        "atomic" => "{\"schemaVersion\":\"2.0\",\"family\":\"atomic\",\"id\":\"Example.Value\",\"storage\":\"string\"}",
        "composite" => "{\"schemaVersion\":\"2.0\",\"family\":\"composite\",\"id\":\"Example.Pair\",\"parts\":[{\"name\":\"left\",\"type\":\"string\"}],\"encoding\":{\"kind\":\"delimited\",\"delimiter\":\":\"}}",
        _ => throw new ArgumentOutOfRangeException(nameof(family)),
    };

    private static (PortableDefinitionDocument? Document, IReadOnlyList<GenerationDiagnostic> Diagnostics) Parse(string family, string json)
    {
        var diagnostics = new List<GenerationDiagnostic>();
        var result = new PortableJsonDefinitionFrontend().ParseAndValidate(
            new DefinitionBatch([new DefinitionInput($"value.{family}.json", json)]),
            diagnostics,
            CancellationToken.None);
        return (result?.Value.Definitions.SingleOrDefault(), diagnostics);
    }
}
