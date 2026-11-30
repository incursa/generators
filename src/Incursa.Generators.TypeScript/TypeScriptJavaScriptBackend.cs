namespace Incursa.Generators.TypeScript;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Incursa.Generators.Engine;

/// <summary>Generates ES2022 JavaScript modules and matching TypeScript declarations from the shared semantic IR.</summary>
public sealed class TypeScriptJavaScriptBackend : IGenerationBackend<SemanticIrModel>
{
    private static readonly string[] CapabilityNames =
    [
        "value.validation", "value.normalization", "value.factories.create", "value.factories.tryCreate",
        "value.parsing.parse", "value.parsing.tryParse", "value.formatting.canonical",
        "value.conversions.fromStorage.explicit", "value.conversions.fromStorage.implicit",
        "value.conversions.toStorage.explicit", "value.conversions.toStorage.implicit",
        "value.operators.equality", "value.operators.ordering", "value.serialization.scalar",
        "value.serialization.propertyNames", "value.integrations.json", "value.numeric.overflow.checked",
        "value.numeric.fidelity.exact", "value.numeric.fidelity.approximate",
        "value.numeric.rounding.toEven", "value.numeric.rounding.awayFromZero", "value.numeric.rounding.towardZero",
        "value.numeric.rounding.floor", "value.numeric.rounding.ceiling",
        "value.transforms.fixed", "value.transforms.affine", "value.transforms.external",
        "value.metadata.authorityIdentities", "value.metadata.deprecationHistory", "value.metadata.provenance",
        "value.catalog.matching", "value.catalog.search", "value.catalog.history",
        "value.quantity.dimensions", "value.quantity.kinds", "value.quantity.compatibility",
    ];

    private static readonly KeyValuePair<SemanticPrimitiveKind, string>[] PrimitiveMappings =
    [
        new(SemanticPrimitiveKind.String, "string"), new(SemanticPrimitiveKind.Boolean, "boolean"),
        new(SemanticPrimitiveKind.Int8, "number"), new(SemanticPrimitiveKind.Int16, "number"),
        new(SemanticPrimitiveKind.Int32, "number"), new(SemanticPrimitiveKind.UInt8, "number"),
        new(SemanticPrimitiveKind.UInt16, "number"), new(SemanticPrimitiveKind.UInt32, "number"),
        new(SemanticPrimitiveKind.Int64, "bigint"), new(SemanticPrimitiveKind.UInt64, "bigint"),
        new(SemanticPrimitiveKind.BigInteger, "bigint"), new(SemanticPrimitiveKind.Decimal, "canonical-decimal-string"),
        new(SemanticPrimitiveKind.Rational, "canonical-rational-string"), new(SemanticPrimitiveKind.Guid, "canonical-guid-string"),
        new(SemanticPrimitiveKind.Date, "iso-date-string"), new(SemanticPrimitiveKind.Time, "iso-time-string"),
        new(SemanticPrimitiveKind.DateTime, "iso-date-time-string"), new(SemanticPrimitiveKind.Duration, "duration-string"),
    ];

    public BackendCapabilityProfile Capabilities { get; } = new("typescript-javascript.es2022", "2.0", CapabilityNames);

    public IReadOnlyList<GeneratedArtifact> LowerAndEmit(
        SemanticDocument<SemanticIrModel> document,
        ICollection<GenerationDiagnostic> diagnostics,
        CancellationToken cancellationToken)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (diagnostics is null) throw new ArgumentNullException(nameof(diagnostics));
        cancellationToken.ThrowIfCancellationRequested();
        var model = document.Value;
        var dynamicCapabilities = Capabilities.Capabilities.Concat(
            model.Definitions.SelectMany(static definition => definition.Transforms)
                .Where(static transform => transform.Capability is not null)
                .Select(static transform => "transform.external." + transform.Capability!));
        var profile = new SemanticBackendProfile(
            new BackendCapabilityProfile(Capabilities.BackendId, Capabilities.BackendVersion, dynamicCapabilities),
            [SemanticIrModel.CurrentVersion],
            PrimitiveMappings,
            supportedExactNumberKinds: Enum.GetValues(typeof(SemanticExactNumberKind)).Cast<SemanticExactNumberKind>(),
            supportedTransformKinds: Enum.GetValues(typeof(SemanticTransformKind)).Cast<SemanticTransformKind>(),
            supportedExactnessModes: ["exact", "approximate", "contextual"],
            supportedOverflowPolicies: ["backendDefault", "checked", "saturating"],
            supportedRoundingModes: ["none", "toEven", "awayFromZero", "towardZero", "floor", "ceiling"],
            supportedInversePolicies: ["forbidden", "allowed", "required"],
            supportedCompositionPolicies: ["forbidden", "allowed", "required"]);
        if (!SemanticBackendNegotiator.Validate(model, profile, diagnostics)) return [];
        return TypeScriptJavaScriptEmitter.Emit(model, diagnostics, cancellationToken);
    }
}
