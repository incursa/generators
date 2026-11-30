namespace Incursa.Generators.Tests;

using Incursa.Generators.Engine;
using Shouldly;
using System.Text.Json;

public sealed class PortableJsonDefinitionFrontendTests
{
    [Fact]
    public void Json_frontend_preserves_pointer_line_and_column_source_locations()
    {
        var json = """
            {
              "schemaVersion": "2.0",
              "family": "catalog",
              "id": "Example.Code",
              "values": {
                "A": {
                  "identity": "A"
                }
              }
            }
            """;

        var result = Parse("value.catalog.json", json);

        var document = result.Document.ShouldNotBeNull();
        var member = document.Locations.Find("/values/A");
        member.Path.ShouldBe("value.catalog.json");
        member.Line.ShouldBe(6);
        member.Column.ShouldBe(5);
        var identity = document.Locations.Find("/values/A/identity");
        identity.Line.ShouldBe(7);
        identity.Column.ShouldBe(7);
        json.Substring(identity.SpanStart!.Value, identity.SpanLength!.Value).ShouldBe("\"identity\"");
        document.Locations.Find("/values/A/missing").Line.ShouldBe(6);
    }

    [Fact]
    public void Property_order_schema_annotation_and_line_endings_do_not_change_canonical_semantics()
    {
        var first = Parse("a.catalog.json", """
            {
              "$schema": "../../schemas/v2/catalog.schema.json",
              "schemaVersion": "2.0",
              "family": "catalog",
              "id": "Example.Code",
              "values": { "A": { "identity": "A" } }
            }
            """);
        var second = Parse("b.catalog.json", "{\r\n\"values\":{\"A\":{\"identity\":\"A\"}},\"id\":\"Example.Code\",\"family\":\"catalog\",\"schemaVersion\":\"2.0\"}");

        first.Document.ShouldNotBeNull();
        second.Document.ShouldNotBeNull();
        first.Document.CanonicalSemanticJson.ShouldBe(second.Document.CanonicalSemanticJson);
        first.Document.CanonicalSemanticJson.ShouldNotContain("$schema");
    }

    [Fact]
    public void Duplicate_keys_fail_with_a_precise_source_location()
    {
        var json = """
            {
              "schemaVersion": "2.0",
              "family": "catalog",
              "id": "Example.One",
              "id": "Example.Two",
              "values": { "A": { "identity": "A" } }
            }
            """;
        var result = Parse("duplicate.catalog.json", json);

        result.Document.ShouldBeNull();
        var diagnostic = result.Diagnostics.Single();
        diagnostic.Id.ShouldBe("GENV2107");
        diagnostic.Location!.Path.ShouldBe("duplicate.catalog.json");
        diagnostic.Location.Line.ShouldBe(5);
        diagnostic.Location.Column.ShouldNotBeNull();
        diagnostic.Location.Column.Value.ShouldBeGreaterThan(1);
        json.Substring(diagnostic.Location.SpanStart!.Value, diagnostic.Location.SpanLength!.Value).ShouldBe("\"id\"");
    }

    [Fact]
    public void Malformed_JSON_fails_with_a_source_location()
    {
        var result = Parse("broken.atomic.json", "{\n  \"schemaVersion\": \"2.0\",\n  \"family\": \"atomic\",");

        result.Document.ShouldBeNull();
        var diagnostic = result.Diagnostics.Single();
        diagnostic.Id.ShouldBe("GENV2102");
        diagnostic.Location!.Path.ShouldBe("broken.atomic.json");
        diagnostic.Location.Line.ShouldNotBeNull();
        diagnostic.Location.Column.ShouldNotBeNull();
    }

    [Fact]
    public void Unsupported_versions_and_target_language_keys_are_rejected()
    {
        var result = Parse("future.atomic.json", """
            {
              "schemaVersion": "3.0",
              "family": "atomic",
              "id": "Example.Value",
              "namespace": "Example.Generated",
              "storage": "string"
            }
            """);

        result.Document.ShouldBeNull();
        result.Diagnostics.Any(static item =>
            string.Equals(item.Id, "GENV2104", StringComparison.Ordinal)
            && item.Location != null
            && string.Equals(item.Location.Pointer, "/schemaVersion", StringComparison.Ordinal)).ShouldBeTrue();
        result.Diagnostics.Any(static item =>
            string.Equals(item.Id, "GENV2109", StringComparison.Ordinal)
            && item.Location != null
            && string.Equals(item.Location.Pointer, "/namespace", StringComparison.Ordinal)).ShouldBeTrue();
    }

    [Fact]
    public void YAML_is_explicitly_rejected()
    {
        var diagnostics = new List<GenerationDiagnostic>();
        var frontend = new PortableJsonDefinitionFrontend();

        var result = frontend.ParseAndValidate(
            new DefinitionBatch([new DefinitionInput("value.atomic.yaml", "schemaVersion: '2.0'")]),
            diagnostics,
            TestContext.Current.CancellationToken);

        result.ShouldBeNull();
        diagnostics.Single().Id.ShouldBe("GENV2110");
    }

    [Fact]
    public void Family_and_explicit_discovery_suffix_must_agree()
    {
        var result = Parse(
            "value.catalog.json",
            "{\"schemaVersion\":\"2.0\",\"family\":\"atomic\",\"id\":\"Example.Value\",\"storage\":\"string\"}");

        result.Document.ShouldBeNull();
        result.Diagnostics.Single().Id.ShouldBe("GENV2111");
        result.Diagnostics.Single().Location!.Pointer.ShouldBe("/family");
    }

    [Fact]
    public void JSON_and_optional_CSharp_frontends_share_one_normalized_document_contract()
    {
        const string json = "{\"schemaVersion\":\"2.0\",\"family\":\"atomic\",\"id\":\"Example.Value\",\"storage\":\"string\"}";
        var jsonResult = Parse("value.atomic.json", json);
        using var syntax = JsonDocument.Parse(json);
        var diagnostics = new List<GenerationDiagnostic>();
        var csharpDocument = PortableJsonDefinitionFrontend.NormalizePortableDocument(
            syntax.RootElement,
            AuthoringFrontendKind.CSharp,
            new SourceLocation("Value.cs", "/Example.Value"),
            diagnostics);

        diagnostics.ShouldBeEmpty();
        csharpDocument.ShouldNotBeNull();
        csharpDocument.CanonicalSemanticJson.ShouldBe(jsonResult.Document!.CanonicalSemanticJson);
        csharpDocument.Frontend.ShouldBe(AuthoringFrontendKind.CSharp);
    }

    [Fact]
    public void Conflicting_authoritative_frontends_fail_instead_of_merging()
    {
        const string json = "{\"schemaVersion\":\"2.0\",\"family\":\"atomic\",\"id\":\"Example.Value\",\"storage\":\"string\"}";
        var jsonDocument = Parse("value.atomic.json", json).Document!;
        using var syntax = JsonDocument.Parse(json);
        var diagnostics = new List<GenerationDiagnostic>();
        var csharpDocument = PortableJsonDefinitionFrontend.NormalizePortableDocument(
            syntax.RootElement,
            AuthoringFrontendKind.CSharp,
            new SourceLocation("Value.cs", "/Example.Value"),
            diagnostics)!;

        var set = PortableDefinitionSet.CreateValidated([jsonDocument, csharpDocument], diagnostics);

        set.ShouldBeNull();
        var conflict = diagnostics.Single();
        conflict.Id.ShouldBe("GENV2108");
        conflict.RelatedLocations.ShouldNotBeNull();
        conflict.RelatedLocations.Count.ShouldBe(1);
    }

    [Fact]
    public void Exact_integer_digits_are_preserved_without_precision_loss()
    {
        var result = Parse("large.atomic.json", """
            {
              "schemaVersion": "2.0",
              "family": "atomic",
              "id": "Example.Large",
              "storage": "bigInteger",
              "validation": {
                "minimum": {
                  "kind": "integer",
                  "value": "1234567890123456789012345678901234567890"
                }
              }
            }
            """);

        result.Document.ShouldNotBeNull();
        result.Document.CanonicalSemanticJson.ShouldContain("1234567890123456789012345678901234567890");
    }

    private static (PortableDefinitionDocument? Document, IReadOnlyList<GenerationDiagnostic> Diagnostics) Parse(string path, string content)
    {
        var diagnostics = new List<GenerationDiagnostic>();
        var frontend = new PortableJsonDefinitionFrontend();
        var result = frontend.ParseAndValidate(
            new DefinitionBatch([new DefinitionInput(path, content)]),
            diagnostics,
            TestContext.Current.CancellationToken);
        return (result?.Value.Definitions.Single(), diagnostics);
    }
}
