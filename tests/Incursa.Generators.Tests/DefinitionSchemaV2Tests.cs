namespace Incursa.Generators.Tests;

using Json.Schema;
using System.Text.Json;
using Shouldly;

public sealed class DefinitionSchemaV2Tests
{
    [Fact]
    public void Schemas_have_unique_canonical_ids_and_resolvable_local_references()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "SchemaV2");
        var files = Directory.GetFiles(root, "*.schema.json", SearchOption.TopDirectoryOnly);
        files.Length.ShouldBe(5);

        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var file in files)
        {
            using var document = JsonDocument.Parse(File.ReadAllText(file));
            var schema = document.RootElement;
            schema.GetProperty("$schema").GetString().ShouldBe("https://json-schema.org/draft/2020-12/schema");
            ids.Add(schema.GetProperty("$id").GetString()!).ShouldBeTrue();
            ValidateReferences(schema, root);
        }
    }

    [Fact]
    public void Portable_examples_are_versioned_and_contain_no_target_language_keys()
    {
        var examples = Path.Combine(AppContext.BaseDirectory, "SchemaV2", "Examples");
        var forbidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "namespace", "csharpType", "attribute", "expression", "roslynSymbol", "clrType",
        };

        foreach (var file in Directory.GetFiles(examples, "*.json"))
        {
            using var document = JsonDocument.Parse(File.ReadAllText(file));
            document.RootElement.GetProperty("schemaVersion").GetString().ShouldBe("2.0");
            new[] { "catalog", "atomic", "composite" }.ShouldContain(document.RootElement.GetProperty("family").GetString());
            AssertNoForbiddenKeys(document.RootElement, forbidden);
        }
    }

    [Fact]
    public void Portable_examples_validate_against_their_family_schemas()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "SchemaV2");
        var registry = new SchemaRegistry();
        var buildOptions = new BuildOptions { SchemaRegistry = registry };
        _ = JsonSchema.FromFile(Path.Combine(root, "common.schema.json"), buildOptions);

        var schemas = new Dictionary<string, JsonSchema>(StringComparer.Ordinal)
        {
            ["catalog"] = JsonSchema.FromFile(Path.Combine(root, "catalog.schema.json"), buildOptions),
            ["atomic"] = JsonSchema.FromFile(Path.Combine(root, "atomic.schema.json"), buildOptions),
            ["composite"] = JsonSchema.FromFile(Path.Combine(root, "composite.schema.json"), buildOptions),
        };

        foreach (var file in Directory.GetFiles(Path.Combine(root, "Examples"), "*.json"))
        {
            using var document = JsonDocument.Parse(File.ReadAllText(file));
            var family = document.RootElement.GetProperty("family").GetString()!;
            var result = schemas[family].Evaluate(document.RootElement, new EvaluationOptions { OutputFormat = OutputFormat.List });
            result.IsValid.ShouldBeTrue($"{Path.GetFileName(file)} failed schema validation: {JsonSerializer.Serialize(result)}");
        }
    }

    private static void ValidateReferences(JsonElement element, string root)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                if (property.NameEquals("$ref"))
                {
                    var reference = property.Value.GetString()!;
                    var fileName = reference.Split('#')[0];
                    if (fileName.Length > 0)
                    {
                        File.Exists(Path.Combine(root, fileName)).ShouldBeTrue($"Unresolved schema reference '{reference}'.");
                    }
                }

                ValidateReferences(property.Value, root);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray()) ValidateReferences(item, root);
        }
    }

    private static void AssertNoForbiddenKeys(JsonElement element, HashSet<string> forbidden)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                forbidden.Contains(property.Name).ShouldBeFalse($"Portable definition contains target-language key '{property.Name}'.");
                AssertNoForbiddenKeys(property.Value, forbidden);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray()) AssertNoForbiddenKeys(item, forbidden);
        }
    }
}
