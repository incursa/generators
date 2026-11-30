namespace Incursa.Generators.Tests;

using Incursa.Generators.Engine;
using Shouldly;

public sealed class QuantitySemanticsTests
{
    [Fact]
    public void Quantity_dimension_and_kind_are_canonical_and_deterministic()
    {
        var first = Parse(Atomic("Example.Length", """
            ,"quantity":{"kind":"spatial.length","dimension":{"space":{"kind":"integer","value":"1"},"time":{"kind":"rational","numerator":"-1","denominator":"2"}},"compatibleKinds":["spatial.distance"]}
            """));
        var second = Parse(Atomic("Example.Length", """
            ,"quantity":{"kind":"spatial.length","dimension":{"time":{"kind":"rational","numerator":"-1","denominator":"2"},"space":{"kind":"integer","value":"1"}},"compatibleKinds":["spatial.distance"]}
            """));

        first.Diagnostics.ShouldBeEmpty();
        second.Diagnostics.ShouldBeEmpty();
        var quantity = first.Document.ShouldNotBeNull().Value.Definitions.Single().Quantity.ShouldNotBeNull();
        quantity.Kind.ShouldBe("spatial.length");
        quantity.Dimension["space"].ShouldBe(new SemanticDimensionExponent("1", "1"));
        quantity.Dimension["time"].ShouldBe(new SemanticDimensionExponent("-1", "2"));
        first.Document.Value.CanonicalRepresentation.ShouldBe(second.Document.ShouldNotBeNull().Value.CanonicalRepresentation);
    }

    [Fact]
    public void Same_dimension_and_kind_support_fixed_and_affine_transforms()
    {
        var source = Atomic("Example.Source", Quantity("temperature.absolute") + Transforms("Example.Target"));
        var target = Atomic("Example.Target", Quantity("temperature.absolute"));

        var result = Parse(source, target);

        result.Diagnostics.ShouldBeEmpty();
        result.Document.ShouldNotBeNull().Value.Definitions.Single(static item => string.Equals(item.Id, "Example.Source", StringComparison.Ordinal)).Transforms.Count.ShouldBe(2);
    }

    [Fact]
    public void Different_kinds_require_directional_compatibility_and_bidirectional_requires_mutual_permission()
    {
        var source = Atomic("Example.Source", Quantity("spatial.path", "spatial.displacement") + Scale("Example.Target", "sourceToTarget"));
        var target = Atomic("Example.Target", Quantity("spatial.displacement"));
        Parse(source, target).Diagnostics.ShouldBeEmpty();

        var missing = Parse(Atomic("Example.Source", Quantity("spatial.path") + Scale("Example.Target", "sourceToTarget")), target);
        missing.Document.ShouldBeNull();
        missing.Diagnostics.Any(item => string.Equals(item.Id, "GENV2325", StringComparison.Ordinal) && item.Location is not null && string.Equals(item.Location.Pointer, "/transforms/0", StringComparison.Ordinal)).ShouldBeTrue();

        var oneSided = Parse(Atomic("Example.Source", Quantity("spatial.path", "spatial.displacement") + Scale("Example.Target", "bidirectional")), target);
        oneSided.Document.ShouldBeNull();
        oneSided.Diagnostics.ShouldContain(item => item.Id == "GENV2325");

        var mutual = Parse(
            Atomic("Example.Source", Quantity("spatial.path", "spatial.displacement") + Scale("Example.Target", "bidirectional")),
            Atomic("Example.Target", Quantity("spatial.displacement", "spatial.path")));
        mutual.Diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public void Fixed_transforms_reject_incompatible_or_missing_quantity_contracts()
    {
        var incompatible = Parse(
            Atomic("Example.Source", Quantity("spatial.length", dimension: "space") + Scale("Example.Target", "sourceToTarget")),
            Atomic("Example.Target", Quantity("duration.elapsed", dimension: "time")));
        incompatible.Document.ShouldBeNull();
        incompatible.Diagnostics.ShouldContain(item => item.Id == "GENV2325" && item.Message.Contains("identical", StringComparison.Ordinal));

        var mixed = Parse(
            Atomic("Example.Source", Quantity("spatial.length") + Scale("Example.Target", "sourceToTarget")),
            Atomic("Example.Target"));
        mixed.Document.ShouldBeNull();
        mixed.Diagnostics.ShouldContain(item => item.Id == "GENV2325" && item.Message.Contains("quantity-aware", StringComparison.Ordinal));
    }

    [Fact]
    public void External_contextual_transforms_may_cross_dimensions_but_remain_explicit()
    {
        var source = Atomic("Example.Source", Quantity("commercial.amount", dimension: "commercial") + External("Example.Target"));
        var target = Atomic("Example.Target", Quantity("physical.mass", dimension: "mass"));

        var result = Parse(source, target);

        result.Diagnostics.ShouldBeEmpty();
        var transform = result.Document.ShouldNotBeNull().Value.Definitions.Single(static item => string.Equals(item.Id, "Example.Source", StringComparison.Ordinal)).Transforms.Single();
        transform.Kind.ShouldBe(SemanticTransformKind.External);
        transform.ContextRequired.ShouldBeTrue();
        transform.Exactness.ShouldBe("contextual");
    }

    [Theory]
    [InlineData("string", "{\"kind\":\"integer\",\"value\":\"1\"}")]
    [InlineData("decimal", "{\"kind\":\"integer\",\"value\":\"0\"}")]
    [InlineData("decimal", "{\"kind\":\"decimal\",\"coefficient\":\"1\",\"scale\":1}")]
    public void Invalid_quantity_contracts_are_source_diagnosed(string storage, string exponent)
    {
        var result = Parse($"{{\"schemaVersion\":\"2.0\",\"family\":\"atomic\",\"id\":\"Example.Bad\",\"storage\":\"{storage}\",\"quantity\":{{\"kind\":\"example.bad\",\"dimension\":{{\"x\":{exponent}}}}}}}");

        result.Document.ShouldBeNull();
        result.Diagnostics.Any(item => item.Location is not null && item.Location.Pointer.StartsWith("/quantity", StringComparison.Ordinal)).ShouldBeTrue();
    }

    [Fact]
    public void Backends_negotiate_quantity_capabilities_explicitly()
    {
        var parsed = Parse(Atomic("Example.Length", Quantity("spatial.length")));
        var model = parsed.Document.ShouldNotBeNull().Value;
        var limited = new SemanticBackendProfile(
            new BackendCapabilityProfile("limited", "1.0", model.Definitions.Single().Capabilities.GetRequiredBackendCapabilities()),
            [SemanticIrModel.CurrentVersion],
            [new KeyValuePair<SemanticPrimitiveKind, string>(SemanticPrimitiveKind.Decimal, "decimal")]);
        var diagnostics = new List<GenerationDiagnostic>();

        SemanticBackendNegotiator.Validate(model, limited, diagnostics).ShouldBeFalse();
        diagnostics.Count(item => string.Equals(item.Id, "GENV2403", StringComparison.Ordinal) && item.Message.Contains("value.quantity.", StringComparison.Ordinal)).ShouldBe(3);

        var generated = new DeterministicGenerationEngine<SemanticIrModel>(new SemanticIrFrontend(), new CSharpAtomicValueBackend())
            .Generate(new GenerationRequest(new DefinitionBatch([new DefinitionInput("length.atomic.json", QuantityOnlyAtomic("Example.Length", "spatial.length"))])), TestContext.Current.CancellationToken);
        generated.Success.ShouldBeTrue(string.Join(Environment.NewLine, generated.Diagnostics.Select(static item => item.Message)));
        generated.Artifacts.ShouldHaveSingleItem();
    }

    private static string Atomic(string id, string additional = "") =>
        $"{{\"schemaVersion\":\"2.0\",\"family\":\"atomic\",\"id\":\"{id}\",\"storage\":\"decimal\",\"capabilityProfile\":{{\"name\":\"atomic.standard\",\"version\":\"2.0\",\"overrides\":{{\"transforms.fixed\":true,\"transforms.affine\":true,\"transforms.external\":true}}}}{additional}}}";

    private static string QuantityOnlyAtomic(string id, string kind) =>
        $"{{\"schemaVersion\":\"2.0\",\"family\":\"atomic\",\"id\":\"{id}\",\"storage\":\"decimal\",\"quantity\":{{\"kind\":\"{kind}\",\"dimension\":{{\"space\":{{\"kind\":\"integer\",\"value\":\"1\"}}}}}}}}";

    private static string Quantity(string kind, string? compatible = null, string dimension = "space") =>
        $",\"quantity\":{{\"kind\":\"{kind}\",\"dimension\":{{\"{dimension}\":{{\"kind\":\"integer\",\"value\":\"1\"}}}}{(compatible is null ? string.Empty : $",\"compatibleKinds\":[\"{compatible}\"]")}}}";

    private static string Scale(string target, string direction) =>
        $",\"transforms\":[{{\"name\":\"scale\",\"target\":\"{target}\",\"kind\":\"scale\",\"scale\":{{\"kind\":\"integer\",\"value\":\"1\"}},\"direction\":\"{direction}\",\"exactness\":\"exact\",\"overflow\":\"checked\",\"rounding\":\"none\",\"inverse\":\"allowed\",\"composition\":\"allowed\"}}]";

    private static string Transforms(string target) =>
        $",\"transforms\":[{{\"name\":\"affine\",\"target\":\"{target}\",\"kind\":\"affine\",\"scale\":{{\"kind\":\"integer\",\"value\":\"1\"}},\"offset\":{{\"kind\":\"integer\",\"value\":\"32\"}},\"direction\":\"bidirectional\",\"exactness\":\"exact\",\"overflow\":\"checked\",\"rounding\":\"none\",\"inverse\":\"required\",\"composition\":\"allowed\"}},{{\"name\":\"scale\",\"target\":\"{target}\",\"kind\":\"scale\",\"scale\":{{\"kind\":\"rational\",\"numerator\":\"5\",\"denominator\":\"9\"}},\"direction\":\"bidirectional\",\"exactness\":\"exact\",\"overflow\":\"checked\",\"rounding\":\"none\",\"inverse\":\"allowed\",\"composition\":\"allowed\"}}]";

    private static string External(string target) =>
        $",\"transforms\":[{{\"name\":\"context\",\"target\":\"{target}\",\"kind\":\"external\",\"capability\":\"example.context\",\"direction\":\"sourceToTarget\",\"exactness\":\"contextual\",\"contextRequired\":true,\"inverse\":\"forbidden\",\"composition\":\"forbidden\"}}]";

    private static (SemanticDocument<SemanticIrModel>? Document, IReadOnlyList<GenerationDiagnostic> Diagnostics) Parse(params string[] definitions)
    {
        var diagnostics = new List<GenerationDiagnostic>();
        var batch = new DefinitionBatch(definitions.Select((content, index) => new DefinitionInput($"value-{index}.atomic.json", content)));
        var document = new SemanticIrFrontend().ParseAndValidate(batch, diagnostics, TestContext.Current.CancellationToken);
        return (document, diagnostics);
    }
}
