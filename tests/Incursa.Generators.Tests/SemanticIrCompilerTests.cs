namespace Incursa.Generators.Tests;

using Incursa.Generators.Engine;
using Shouldly;

public sealed class SemanticIrCompilerTests
{
    [Fact]
    public void Representative_families_compile_to_versioned_language_neutral_ir()
    {
        var result = Parse(RepresentativeDefinitions());

        result.Diagnostics.ShouldBeEmpty();
        var model = result.Document.ShouldNotBeNull().Value;
        model.Version.ShouldBe("2.0");
        model.Definitions.Count.ShouldBe(3);
        var catalog = model.Definitions.Single(item => string.Equals(item.Id, "Example.Code", StringComparison.Ordinal));
        catalog.Family.ShouldBe(PortableDefinitionFamily.Catalog);
        catalog.DefaultBehavior.ShouldBe("invalid");
        catalog.Parsing.ShouldBe(new SemanticParsingPolicy("ordinalIgnoreCase", true));
        catalog.Metadata.Single().Type.Primitive.ShouldBe(SemanticPrimitiveKind.Int32);
        catalog.Members.Count.ShouldBe(2);
        catalog.Members.Single(item => string.Equals(item.Name, "USD", StringComparison.Ordinal)).ParseAliases.Single().Value.ShouldBe("usd-code");
        catalog.Members.Single(item => string.Equals(item.Name, "USD", StringComparison.Ordinal)).SearchAliases.Single().Value.ShouldBe("dollar");
        catalog.Members.Single(item => string.Equals(item.Name, "USD", StringComparison.Ordinal)).HistoricalIdentities.Single().Value.ShouldBe("US$");
        catalog.Members.Single(item => string.Equals(item.Name, "Old", StringComparison.Ordinal)).ReplacedBy.ShouldBe("USD");
        catalog.Members.Single(item => string.Equals(item.Name, "USD", StringComparison.Ordinal)).AuthorityIdentities.Single().Authority.ShouldBe("example");

        var atomic = model.Definitions.Single(item => string.Equals(item.Id, "Example.Amount", StringComparison.Ordinal));
        atomic.Storage.ShouldNotBeNull().Primitive.ShouldBe(SemanticPrimitiveKind.Decimal);
        atomic.Validation.Single().Name.ShouldBe("minimum");
        atomic.Validation.Single().ExactNumber.ShouldNotBeNull().Coefficient.ShouldBe("0");

        var composite = model.Definitions.Single(item => string.Equals(item.Id, "Example.Pair", StringComparison.Ordinal));
        composite.Parts.Count.ShouldBe(2);
        composite.Parts[0].Type.DefinitionId.ShouldBe("Example.Code");
        composite.Encoding.ShouldNotBeNull().Delimiter.ShouldBe(":");
        model.CanonicalRepresentation.ShouldNotContain("namespace");
        model.CanonicalRepresentation.ShouldContain("authorityIdentities");
        model.CanonicalRepresentation.ShouldContain("parseAliases");
        model.CanonicalRepresentation.ShouldNotContain("\"aliases\"");
        model.CanonicalRepresentation.ShouldContain("\"numeric.overflow\":\"checked\"");
        model.CanonicalRepresentation.ShouldNotContain("\"transforms\"");
    }

    [Fact]
    public void Explicit_standard_profile_and_omitted_profile_produce_identical_ir()
    {
        const string omitted = "{\"schemaVersion\":\"2.0\",\"family\":\"atomic\",\"id\":\"Example.Value\",\"storage\":\"string\"}";
        const string explicitProfile = "{\"schemaVersion\":\"2.0\",\"family\":\"atomic\",\"id\":\"Example.Value\",\"storage\":\"string\",\"capabilityProfile\":{\"name\":\"atomic.standard\",\"version\":\"2.0\"}}";

        var first = Parse(new DefinitionBatch([new DefinitionInput("value.atomic.json", omitted)])).Document.ShouldNotBeNull();
        var second = Parse(new DefinitionBatch([new DefinitionInput("value.atomic.json", explicitProfile)])).Document.ShouldNotBeNull();

        first.CanonicalRepresentation.ShouldBe(second.CanonicalRepresentation);
    }

    [Fact]
    public void Nullable_primitive_metadata_is_preserved_in_canonical_ir()
    {
        const string json = "{\"schemaVersion\":\"2.0\",\"family\":\"catalog\",\"id\":\"Example.Code\",\"metadata\":{\"note\":{\"type\":{\"primitive\":\"string\",\"nullable\":true}}},\"values\":{\"A\":{\"identity\":\"A\"}}}";

        var document = Parse(new DefinitionBatch([new DefinitionInput("code.catalog.json", json)])).Document.ShouldNotBeNull();

        document.Value.CanonicalRepresentation.ShouldContain("\"type\":{\"primitive\":\"string\",\"nullable\":true}");
    }

    [Fact]
    public void Repeated_compilation_has_stable_ir_equality_and_hashes()
    {
        var first = Parse(RepresentativeDefinitions()).Document.ShouldNotBeNull().Value;
        var second = Parse(RepresentativeDefinitions()).Document.ShouldNotBeNull().Value;

        first.ShouldBe(second);
        first.GetHashCode().ShouldBe(second.GetHashCode());
        ContentHash.Compute(first.CanonicalRepresentation).ShouldBe(ContentHash.Compute(second.CanonicalRepresentation));
    }

    [Fact]
    public void Parsing_ambiguity_reports_primary_and_related_member_locations()
    {
        var json = """
            {
              "schemaVersion": "2.0",
              "family": "catalog",
              "id": "Example.Code",
              "parsing": { "comparison": "ordinalIgnoreCase", "trim": true },
              "values": {
                "A": { "identity": "A" },
                "B": { "identity": "B", "aliases": [" a "] }
              }
            }
            """;

        var result = Parse(new DefinitionBatch([new DefinitionInput("code.catalog.json", json)]));

        result.Document.ShouldBeNull();
        var diagnostic = result.Diagnostics.Single(item => string.Equals(item.Id, "GENV2304", StringComparison.Ordinal));
        diagnostic.Location.ShouldNotBeNull().Pointer.ShouldBe("/values/B/aliases/0");
        diagnostic.RelatedLocations.ShouldNotBeNull().Single().Pointer.ShouldBe("/values/A/identity");
        diagnostic.Location.Line.ShouldBe(8);
    }

    [Theory]
    [InlineData("{\"schemaVersion\":\"2.0\",\"family\":\"atomic\",\"id\":\"Example.Value\",\"storage\":\"string\",\"mystery\":true}", "GENV2301", "/mystery")]
    [InlineData("{\"schemaVersion\":\"2.0\",\"family\":\"atomic\",\"id\":\"Example.Value\",\"storage\":\"int32\",\"normalization\":[\"trim\"]}", "GENV2306", "/normalization")]
    [InlineData("{\"schemaVersion\":\"2.0\",\"family\":\"composite\",\"id\":\"Example.Pair\",\"parts\":[{\"name\":\"value\",\"type\":{\"definition\":\"Missing.Value\"}}],\"encoding\":{\"kind\":\"delimited\",\"delimiter\":\":\"}}", "GENV2310", "/parts/0/type")]
    public void Semantic_validation_failures_are_stable_and_source_addressable(string json, string id, string pointer)
    {
        var suffix = json.Contains("\"atomic\"", StringComparison.Ordinal) ? "atomic" : "composite";
        var result = Parse(new DefinitionBatch([new DefinitionInput($"value.{suffix}.json", json)]));

        result.Document.ShouldBeNull();
        var diagnostic = result.Diagnostics.Single(item => string.Equals(item.Id, id, StringComparison.Ordinal));
        diagnostic.Location.ShouldNotBeNull().Pointer.ShouldBe(pointer);
    }

    [Fact]
    public void Malformed_nested_shapes_report_a_diagnostic_instead_of_throwing()
    {
        const string json = "{\"schemaVersion\":\"2.0\",\"family\":\"catalog\",\"id\":\"Example.Code\",\"values\":[]}";

        var result = Parse(new DefinitionBatch([new DefinitionInput("code.catalog.json", json)]));

        result.Document.ShouldBeNull();
        var diagnostic = result.Diagnostics.Single(item => string.Equals(item.Id, "GENV2302", StringComparison.Ordinal));
        diagnostic.Location.ShouldNotBeNull().Pointer.ShouldBe("/values");
    }

    [Fact]
    public void Two_backends_consume_the_same_validated_ir_and_preserve_semantic_behavior()
    {
        var parsed = Parse(RepresentativeDefinitions()).Document.ShouldNotBeNull();
        var requirements = parsed.Value.Definitions.SelectMany(static item => item.Capabilities.GetRequiredBackendCapabilities()).Distinct(StringComparer.Ordinal).ToArray();
        var first = new ProjectionBackend("backend-a", requirements, includeDecimal: true);
        var second = new ProjectionBackend("backend-b", requirements, includeDecimal: true);
        var request = new GenerationRequest(RepresentativeDefinitions());

        var firstResult = new DeterministicGenerationEngine<SemanticIrModel>(new SemanticIrFrontend(), first).Generate(request, TestContext.Current.CancellationToken);
        var secondResult = new DeterministicGenerationEngine<SemanticIrModel>(new SemanticIrFrontend(), second).Generate(request, TestContext.Current.CancellationToken);

        firstResult.Success.ShouldBeTrue();
        secondResult.Success.ShouldBeTrue();
        firstResult.SemanticHash.ShouldBe(secondResult.SemanticHash);
        firstResult.Artifacts.Single().Content.ShouldBe(secondResult.Artifacts.Single().Content);
    }

    [Fact]
    public void Backend_negotiation_rejects_missing_type_mapping_and_semantic_capability()
    {
        var parsed = Parse(RepresentativeDefinitions()).Document.ShouldNotBeNull();
        var backend = new ProjectionBackend("limited", Array.Empty<string>(), includeDecimal: false);
        var diagnostics = new List<GenerationDiagnostic>();

        SemanticBackendNegotiator.Validate(parsed.Value, backend.SemanticProfile, diagnostics).ShouldBeFalse();

        diagnostics.ShouldContain(item => string.Equals(item.Id, "GENV2402", StringComparison.Ordinal));
        diagnostics.ShouldContain(item => string.Equals(item.Id, "GENV2403", StringComparison.Ordinal));
        diagnostics.Single(item => string.Equals(item.Id, "GENV2402", StringComparison.Ordinal)).Location.ShouldNotBeNull().Pointer.ShouldBe("/storage");
    }

    [Fact]
    public void Backend_numeric_limits_never_silently_reduce_exact_values()
    {
        const string json = "{\"schemaVersion\":\"2.0\",\"family\":\"atomic\",\"id\":\"Example.Amount\",\"storage\":\"decimal\",\"validation\":{\"maximum\":{\"kind\":\"decimal\",\"coefficient\":\"12345\",\"scale\":2}}}";
        var parsed = Parse(new DefinitionBatch([new DefinitionInput("amount.atomic.json", json)])).Document.ShouldNotBeNull();
        var requirements = parsed.Value.Definitions.Single().Capabilities.GetRequiredBackendCapabilities();
        var profile = new SemanticBackendProfile(
            new BackendCapabilityProfile("bounded", "1.0", requirements),
            new[] { SemanticIrModel.CurrentVersion },
            new[] { new KeyValuePair<SemanticPrimitiveKind, string>(SemanticPrimitiveKind.Decimal, "decimal(4,1)") },
            maximumIntegerBits: null,
            maximumDecimalPrecision: 4,
            maximumDecimalScale: 1);
        var diagnostics = new List<GenerationDiagnostic>();

        SemanticBackendNegotiator.Validate(parsed.Value, profile, diagnostics).ShouldBeFalse();

        var numericDiagnostics = diagnostics.Where(item => string.Equals(item.Id, "GENV2404", StringComparison.Ordinal)).ToArray();
        numericDiagnostics.Length.ShouldBe(2);
        foreach (var diagnostic in numericDiagnostics) diagnostic.Location.ShouldNotBeNull().Pointer.ShouldBe("/validation/maximum");
    }

    private static DefinitionBatch RepresentativeDefinitions() => new(
    [
        new DefinitionInput("code.catalog.json", """
            {
              "schemaVersion": "2.0",
              "family": "catalog",
              "id": "Example.Code",
              "defaultBehavior": "invalid",
              "parsing": { "comparison": "ordinalIgnoreCase", "trim": true },
              "metadata": { "numericCode": { "type": "int32", "required": true } },
              "values": {
                "USD": {
                  "identity": "USD",
                  "aliases": ["usd-code"],
                  "searchAliases": ["dollar"],
                  "historicalIdentities": ["US$"],
                  "authorityIdentities": [{ "authority": "example", "scheme": "alpha", "value": "USD" }],
                  "properties": { "numericCode": 840 },
                  "sources": [{ "sourceId": "example.source", "recordId": "USD" }]
                },
                "Old": { "identity": "OLD", "deprecated": true, "replacedBy": "USD", "properties": { "numericCode": 0 } }
              }
            }
            """),
        new DefinitionInput("amount.atomic.json", """
            {
              "schemaVersion": "2.0",
              "family": "atomic",
              "id": "Example.Amount",
              "storage": "decimal",
              "validation": { "minimum": { "kind": "decimal", "coefficient": "0", "scale": 0 } }
            }
            """),
        new DefinitionInput("pair.composite.json", """
            {
              "schemaVersion": "2.0",
              "family": "composite",
              "id": "Example.Pair",
              "parts": [
                { "name": "code", "type": { "definition": "Example.Code" } },
                { "name": "amount", "type": { "definition": "Example.Amount" } }
              ],
              "encoding": { "kind": "delimited", "delimiter": ":", "escape": "percent", "version": "1" }
            }
            """),
    ]);

    private static (SemanticDocument<SemanticIrModel>? Document, IReadOnlyList<GenerationDiagnostic> Diagnostics) Parse(DefinitionBatch batch)
    {
        var diagnostics = new List<GenerationDiagnostic>();
        var document = new SemanticIrFrontend().ParseAndValidate(batch, diagnostics, CancellationToken.None);
        return (document, diagnostics);
    }

    private sealed class ProjectionBackend : SemanticIrBackend
    {
        public ProjectionBackend(string id, IEnumerable<string> requirements, bool includeDecimal)
            : base(CreateProfile(id, requirements, includeDecimal))
        {
        }

        protected override IReadOnlyList<GeneratedArtifact> EmitValidated(
            SemanticIrModel model,
            ICollection<GenerationDiagnostic> diagnostics,
            CancellationToken cancellationToken) =>
            new[] { new GeneratedArtifact("semantic/projection.json", model.CanonicalRepresentation, "semantic-projection") };

        private static SemanticBackendProfile CreateProfile(string id, IEnumerable<string> requirements, bool includeDecimal)
        {
            var mappings = new List<KeyValuePair<SemanticPrimitiveKind, string>>
            {
                new(SemanticPrimitiveKind.String, "string"),
                new(SemanticPrimitiveKind.Int32, "integer"),
            };
            if (includeDecimal) mappings.Add(new KeyValuePair<SemanticPrimitiveKind, string>(SemanticPrimitiveKind.Decimal, "decimal"));
            return new SemanticBackendProfile(
                new BackendCapabilityProfile(id, "1.0", requirements),
                new[] { SemanticIrModel.CurrentVersion },
                mappings);
        }
    }
}
