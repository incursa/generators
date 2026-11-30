namespace Incursa.Generators.Tests;

using Incursa.Generators.Engine;
using Shouldly;

public sealed class ExactNumberTransformTests
{
    [Fact]
    public void Exact_numbers_and_declarative_transforms_compile_to_deterministic_ir()
    {
        var first = Parse(RepresentativeBatch());
        var second = Parse(RepresentativeBatch());

        first.Diagnostics.ShouldBeEmpty();
        second.Diagnostics.ShouldBeEmpty();
        var source = first.Document.ShouldNotBeNull().Value.Definitions.Single(item => string.Equals(item.Id, "Example.Source", StringComparison.Ordinal));
        source.Transforms.Count.ShouldBe(3);
        source.Transforms.Single(item => item.Kind == SemanticTransformKind.Fixed).Scale!.Kind.ShouldBe(SemanticExactNumberKind.Rational);
        source.Transforms.Single(item => item.Kind == SemanticTransformKind.Affine).Offset!.Value.ShouldBe("32");
        source.Transforms.Single(item => item.Kind == SemanticTransformKind.External).ContextRequired.ShouldBeTrue();
        source.Validation.Single().ExactNumber!.RelativeError.ShouldBe("1e-6");
        source.CanonicalRepresentation.ShouldBe(second.Document.ShouldNotBeNull().Value.Definitions.Single(item => string.Equals(item.Id, "Example.Source", StringComparison.Ordinal)).CanonicalRepresentation);
        source.CanonicalRepresentation.ShouldNotContain("expression");
    }

    [Theory]
    [InlineData("{\"kind\":\"rational\",\"numerator\":\"2\",\"denominator\":\"4\"}", "lowest terms")]
    [InlineData("{\"kind\":\"rational\",\"numerator\":\"1\",\"denominator\":\"0\"}", "greater than zero")]
    [InlineData("{\"kind\":\"decimal\",\"coefficient\":\"120\",\"scale\":2}", "redundant trailing")]
    [InlineData("{\"kind\":\"approximate\",\"value\":\"1.2\",\"precision\":3}", "exactly one")]
    [InlineData("{\"kind\":\"approximate\",\"value\":\"1.2\",\"precision\":3,\"absoluteError\":\"0\"}", "greater than zero")]
    public void Invalid_exact_numbers_are_rejected_without_precision_loss(string number, string message)
    {
        var json = $"{{\"schemaVersion\":\"2.0\",\"family\":\"atomic\",\"id\":\"Example.Value\",\"storage\":\"decimal\",\"validation\":{{\"maximum\":{number}}}}}";

        var result = Parse(new DefinitionBatch([new DefinitionInput("value.atomic.json", json)]));

        result.Document.ShouldBeNull();
        var diagnostic = result.Diagnostics.Single(item => string.Equals(item.Id, "GENV2313", StringComparison.Ordinal));
        diagnostic.Message.ShouldContain(message);
        diagnostic.Location.ShouldNotBeNull().Pointer.ShouldBe("/validation/maximum");
    }

    [Fact]
    public void Transform_capabilities_require_numeric_source_storage()
    {
        var source = Atomic("Example.Source", "string", """
            ,"capabilityProfile":{"name":"atomic.standard","version":"2.0","overrides":{"transforms.fixed":true}},
            "transforms":[{"name":"bad","target":"Example.Target","kind":"scale","scale":{"kind":"integer","value":"0"},"direction":"bidirectional","exactness":"exact","overflow":"checked","rounding":"none","inverse":"forbidden","composition":"forbidden"}]
            """);
        var target = Atomic("Example.Target", "decimal");

        var result = Parse(new DefinitionBatch([new DefinitionInput("source.atomic.json", source), new DefinitionInput("target.atomic.json", target)]));

        result.Document.ShouldBeNull();
        result.Diagnostics.ShouldContain(item => string.Equals(item.Id, "GENV2207", StringComparison.Ordinal));
    }

    [Fact]
    public void Zero_scale_and_incompatible_inverse_are_rejected()
    {
        var source = Atomic("Example.Source", "decimal", """
            ,"capabilityProfile":{"name":"atomic.standard","version":"2.0","overrides":{"transforms.fixed":true}},
            "transforms":[{"name":"bad","target":"Example.Target","kind":"scale","scale":{"kind":"integer","value":"0"},"direction":"bidirectional","exactness":"exact","overflow":"checked","rounding":"none","inverse":"forbidden","composition":"forbidden"}]
            """);

        var result = Parse(new DefinitionBatch([new DefinitionInput("source.atomic.json", source), new DefinitionInput("target.atomic.json", Atomic("Example.Target", "decimal"))]));

        result.Document.ShouldBeNull();
        result.Diagnostics.Count(item => string.Equals(item.Id, "GENV2316", StringComparison.Ordinal)).ShouldBe(2);
    }

    [Fact]
    public void Transform_targets_must_be_numeric_atomic_definitions()
    {
        var source = Atomic("Example.Source", "decimal", """
            ,"capabilityProfile":{"name":"atomic.standard","version":"2.0","overrides":{"transforms.fixed":true}},
            "transforms":[{"name":"bad","target":"Example.Target","kind":"scale","scale":{"kind":"integer","value":"2"},"direction":"sourceToTarget","exactness":"exact","overflow":"checked","rounding":"none","inverse":"forbidden","composition":"forbidden"}]
            """);

        var result = Parse(new DefinitionBatch([new DefinitionInput("source.atomic.json", source), new DefinitionInput("target.atomic.json", Atomic("Example.Target", "string"))]));

        result.Document.ShouldBeNull();
        result.Diagnostics.ShouldContain(item => string.Equals(item.Id, "GENV2318", StringComparison.Ordinal));
    }

    [Fact]
    public void Empty_intervals_are_rejected()
    {
        var source = Atomic("Example.Source", "decimal", """
            ,"capabilityProfile":{"name":"atomic.standard","version":"2.0","overrides":{"transforms.fixed":true}},
            "transforms":[{"name":"bad","target":"Example.Missing","kind":"scale","scale":{"kind":"integer","value":"2"},"direction":"sourceToTarget","exactness":"exact","overflow":"checked","rounding":"none","inverse":"forbidden","composition":"forbidden","domain":{"minimum":{"kind":"integer","value":"2"},"maximum":{"kind":"integer","value":"1"}}}]
            """);

        var result = Parse(new DefinitionBatch([new DefinitionInput("source.atomic.json", source)]));

        result.Document.ShouldBeNull();
        result.Diagnostics.ShouldContain(item => string.Equals(item.Id, "GENV2312", StringComparison.Ordinal));
    }

    [Fact]
    public void Missing_transform_targets_are_rejected()
    {
        var source = Atomic("Example.Source", "decimal", """
            ,"capabilityProfile":{"name":"atomic.standard","version":"2.0","overrides":{"transforms.fixed":true}},
            "transforms":[{"name":"bad","target":"Example.Missing","kind":"scale","scale":{"kind":"integer","value":"2"},"direction":"sourceToTarget","exactness":"exact","overflow":"checked","rounding":"none","inverse":"forbidden","composition":"forbidden"}]
            """);

        var result = Parse(new DefinitionBatch([new DefinitionInput("source.atomic.json", source)]));

        result.Document.ShouldBeNull();
        result.Diagnostics.ShouldContain(item => string.Equals(item.Id, "GENV2317", StringComparison.Ordinal));
    }

    [Fact]
    public void Arbitrary_transform_code_is_rejected_instead_of_ignored()
    {
        var source = Atomic("Example.Source", "decimal", """
            ,"capabilityProfile":{"name":"atomic.standard","version":"2.0","overrides":{"transforms.fixed":true}},
            "transforms":[{"name":"bad","target":"Example.Target","kind":"scale","scale":{"kind":"integer","value":"2"},"direction":"sourceToTarget","exactness":"exact","overflow":"checked","rounding":"none","inverse":"forbidden","composition":"forbidden","expression":"value * 2"}]
            """);

        var result = Parse(new DefinitionBatch([new DefinitionInput("source.atomic.json", source), new DefinitionInput("target.atomic.json", Atomic("Example.Target", "decimal"))]));

        result.Document.ShouldBeNull();
        var diagnostic = result.Diagnostics.Single(item => string.Equals(item.Id, "GENV2109", StringComparison.Ordinal));
        diagnostic.Location.ShouldNotBeNull().Pointer.ShouldBe("/transforms/0/expression");
    }

    [Fact]
    public void Backend_profiles_must_explicitly_support_numeric_and_transform_semantics()
    {
        var model = Parse(RepresentativeBatch()).Document.ShouldNotBeNull().Value;
        var requirements = model.Definitions.SelectMany(static item => item.Capabilities.GetRequiredBackendCapabilities()).Distinct(StringComparer.Ordinal).ToArray();
        var limited = new SemanticBackendProfile(
            new BackendCapabilityProfile("limited", "1.0", requirements),
            [SemanticIrModel.CurrentVersion],
            [new KeyValuePair<SemanticPrimitiveKind, string>(SemanticPrimitiveKind.Decimal, "decimal")],
            maximumDecimalPrecision: 3,
            supportedExactNumberKinds: [SemanticExactNumberKind.Decimal],
            supportedTransformKinds: [SemanticTransformKind.Fixed],
            supportedExactnessModes: ["exact"],
            supportedOverflowPolicies: ["checked"],
            supportedRoundingModes: ["none"],
            supportedInversePolicies: ["forbidden"],
            supportedCompositionPolicies: ["forbidden"]);
        var diagnostics = new List<GenerationDiagnostic>();

        SemanticBackendNegotiator.Validate(model, limited, diagnostics).ShouldBeFalse();

        diagnostics.ShouldContain(item => string.Equals(item.Id, "GENV2405", StringComparison.Ordinal));
        diagnostics.ShouldContain(item => string.Equals(item.Id, "GENV2404", StringComparison.Ordinal));
        diagnostics.ShouldContain(item => string.Equals(item.Id, "GENV2406", StringComparison.Ordinal));
        diagnostics.ShouldContain(item => string.Equals(item.Id, "GENV2407", StringComparison.Ordinal));
        diagnostics.ShouldContain(item => string.Equals(item.Id, "GENV2408", StringComparison.Ordinal));
    }

    [Fact]
    public void Arbitrary_precision_integers_are_preserved_until_a_backend_declares_a_limit()
    {
        const string digits = "12345678901234567890123456789012345678901234567890123456789012345678901234567890";
        var json = Atomic("Example.Huge", "bigInteger", $",\"validation\":{{\"maximum\":{{\"kind\":\"integer\",\"value\":\"{digits}\"}}}}");
        var parsed = Parse(new DefinitionBatch([new DefinitionInput("huge.atomic.json", json)]));
        var model = parsed.Document.ShouldNotBeNull().Value;
        model.Definitions.Single().Validation.Single().ExactNumber!.Value.ShouldBe(digits);
        var requirements = model.Definitions.Single().Capabilities.GetRequiredBackendCapabilities();
        var profile = new SemanticBackendProfile(
            new BackendCapabilityProfile("bounded", "1.0", requirements),
            [SemanticIrModel.CurrentVersion],
            [new KeyValuePair<SemanticPrimitiveKind, string>(SemanticPrimitiveKind.BigInteger, "BigInteger")],
            maximumIntegerBits: 64);
        var diagnostics = new List<GenerationDiagnostic>();

        SemanticBackendNegotiator.Validate(model, profile, diagnostics).ShouldBeFalse();
        diagnostics.Single(item => string.Equals(item.Id, "GENV2404", StringComparison.Ordinal)).Location.ShouldNotBeNull().Pointer.ShouldBe("/validation/maximum");
    }

    [Fact]
    public void Fully_capable_backend_accepts_the_same_validated_ir()
    {
        var model = Parse(RepresentativeBatch()).Document.ShouldNotBeNull().Value;
        var requirements = model.Definitions.SelectMany(static item => item.Capabilities.GetRequiredBackendCapabilities())
            .Append("transform.external.example.context")
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        var profile = new SemanticBackendProfile(
            new BackendCapabilityProfile("portable", "1.0", requirements),
            [SemanticIrModel.CurrentVersion],
            [new KeyValuePair<SemanticPrimitiveKind, string>(SemanticPrimitiveKind.Decimal, "exact-decimal")],
            supportedExactNumberKinds: Enum.GetValues<SemanticExactNumberKind>(),
            supportedTransformKinds: Enum.GetValues<SemanticTransformKind>(),
            supportedExactnessModes: ["approximate", "contextual", "exact"],
            supportedOverflowPolicies: ["checked"],
            supportedRoundingModes: ["none"],
            supportedInversePolicies: ["allowed", "forbidden", "required"],
            supportedCompositionPolicies: ["allowed", "forbidden"]);
        var diagnostics = new List<GenerationDiagnostic>();

        SemanticBackendNegotiator.Validate(model, profile, diagnostics).ShouldBeTrue();
        diagnostics.ShouldBeEmpty();
    }

    private static DefinitionBatch RepresentativeBatch() => new(
    [
        new DefinitionInput("target.atomic.json", Atomic("Example.Target", "decimal")),
        new DefinitionInput("source.atomic.json", Atomic("Example.Source", "decimal", """
            ,"capabilityProfile":{"name":"atomic.standard","version":"2.0","overrides":{"numeric.fidelity":"approximate","numeric.overflow":"checked","transforms.fixed":true,"transforms.affine":true,"transforms.external":true}},
            "validation":{"maximum":{"kind":"approximate","value":"1.25e3","precision":4,"relativeError":"1e-6"}},
            "transforms":[
              {"name":"scale","target":"Example.Target","kind":"scale","scale":{"kind":"rational","numerator":"5","denominator":"9"},"direction":"bidirectional","exactness":"exact","overflow":"checked","rounding":"none","inverse":"allowed","composition":"allowed"},
              {"name":"affine","target":"Example.Target","kind":"affine","scale":{"kind":"decimal","coefficient":"18","scale":1},"offset":{"kind":"integer","value":"32"},"direction":"bidirectional","exactness":"exact","overflow":"checked","rounding":"none","inverse":"required","composition":"allowed","domain":{"minimum":{"kind":"integer","value":"-100"},"maximum":{"kind":"integer","value":"100"}}},
              {"name":"context","target":"Example.Target","kind":"external","capability":"example.context","direction":"sourceToTarget","exactness":"contextual","contextRequired":true,"inverse":"forbidden","composition":"forbidden"}
            ]
            """)),
    ]);

    private static string Atomic(string id, string storage, string additional = "") =>
        $"{{\"schemaVersion\":\"2.0\",\"family\":\"atomic\",\"id\":\"{id}\",\"storage\":\"{storage}\"{additional}}}";

    private static (SemanticDocument<SemanticIrModel>? Document, IReadOnlyList<GenerationDiagnostic> Diagnostics) Parse(DefinitionBatch batch)
    {
        var diagnostics = new List<GenerationDiagnostic>();
        var document = new SemanticIrFrontend().ParseAndValidate(batch, diagnostics, CancellationToken.None);
        return (document, diagnostics);
    }
}
