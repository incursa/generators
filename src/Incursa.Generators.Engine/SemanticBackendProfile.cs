namespace Incursa.Generators.Engine;

public sealed class SemanticBackendProfile : IEquatable<SemanticBackendProfile>
{
    private readonly string[] supportedIrVersions;
    private readonly KeyValuePair<SemanticPrimitiveKind, string>[] primitiveMappings;
    private readonly SemanticExactNumberKind[] exactNumberKinds;
    private readonly SemanticTransformKind[] transformKinds;
    private readonly string[] exactnessModes;
    private readonly string[] overflowPolicies;
    private readonly string[] roundingModes;
    private readonly string[] inversePolicies;
    private readonly string[] compositionPolicies;

    public SemanticBackendProfile(
        BackendCapabilityProfile capabilities,
        IEnumerable<string> supportedIrVersions,
        IEnumerable<KeyValuePair<SemanticPrimitiveKind, string>> primitiveMappings,
        int? maximumIntegerBits = null,
        int? maximumDecimalPrecision = null,
        int? maximumDecimalScale = null,
        IEnumerable<SemanticExactNumberKind>? supportedExactNumberKinds = null,
        IEnumerable<SemanticTransformKind>? supportedTransformKinds = null,
        IEnumerable<string>? supportedExactnessModes = null,
        IEnumerable<string>? supportedOverflowPolicies = null,
        IEnumerable<string>? supportedRoundingModes = null,
        IEnumerable<string>? supportedInversePolicies = null,
        IEnumerable<string>? supportedCompositionPolicies = null)
    {
        Capabilities = capabilities ?? throw new ArgumentNullException(nameof(capabilities));
        if (supportedIrVersions is null) throw new ArgumentNullException(nameof(supportedIrVersions));
        if (primitiveMappings is null) throw new ArgumentNullException(nameof(primitiveMappings));
        this.supportedIrVersions = supportedIrVersions.Distinct(StringComparer.Ordinal).OrderBy(static item => item, StringComparer.Ordinal).ToArray();
        this.primitiveMappings = primitiveMappings.OrderBy(static item => item.Key).ToArray();
        if (this.primitiveMappings.GroupBy(static item => item.Key).Any(static item => item.Count() > 1))
        {
            throw new ArgumentException("A semantic primitive may have only one backend representation.", nameof(primitiveMappings));
        }

        MaximumIntegerBits = maximumIntegerBits;
        MaximumDecimalPrecision = maximumDecimalPrecision;
        MaximumDecimalScale = maximumDecimalScale;
        exactNumberKinds = (supportedExactNumberKinds ?? InferExactNumberKinds(this.primitiveMappings)).Distinct().OrderBy(static item => item).ToArray();
        transformKinds = (supportedTransformKinds ?? Array.Empty<SemanticTransformKind>()).Distinct().OrderBy(static item => item).ToArray();
        exactnessModes = Normalize(supportedExactnessModes ?? new[] { "exact" });
        overflowPolicies = Normalize(supportedOverflowPolicies ?? new[] { "backendDefault", "checked" });
        roundingModes = Normalize(supportedRoundingModes ?? new[] { "none" });
        inversePolicies = Normalize(supportedInversePolicies ?? new[] { "forbidden" });
        compositionPolicies = Normalize(supportedCompositionPolicies ?? new[] { "forbidden" });
    }

    public BackendCapabilityProfile Capabilities { get; }

    public IReadOnlyList<string> SupportedIrVersions => supportedIrVersions;

    public IReadOnlyDictionary<SemanticPrimitiveKind, string> PrimitiveMappings =>
        new System.Collections.ObjectModel.ReadOnlyDictionary<SemanticPrimitiveKind, string>(
            primitiveMappings.ToDictionary(static item => item.Key, static item => item.Value));

    public int? MaximumIntegerBits { get; }

    public int? MaximumDecimalPrecision { get; }

    public int? MaximumDecimalScale { get; }

    public IReadOnlyList<SemanticExactNumberKind> SupportedExactNumberKinds => exactNumberKinds;

    public IReadOnlyList<SemanticTransformKind> SupportedTransformKinds => transformKinds;

    public bool SupportsIr(string version) => Array.BinarySearch(supportedIrVersions, version, StringComparer.Ordinal) >= 0;

    public bool Supports(SemanticExactNumberKind kind) => Array.BinarySearch(exactNumberKinds, kind) >= 0;

    public bool Supports(SemanticTransformKind kind) => Array.BinarySearch(transformKinds, kind) >= 0;

    public bool SupportsExactness(string value) => Contains(exactnessModes, value);

    public bool SupportsOverflow(string value) => Contains(overflowPolicies, value);

    public bool SupportsRounding(string value) => Contains(roundingModes, value);

    public bool SupportsInverse(string value) => Contains(inversePolicies, value);

    public bool SupportsComposition(string value) => Contains(compositionPolicies, value);

    public bool TryMap(SemanticPrimitiveKind primitive, out string representation)
    {
        foreach (var mapping in primitiveMappings)
        {
            if (mapping.Key == primitive)
            {
                representation = mapping.Value;
                return true;
            }
        }

        representation = string.Empty;
        return false;
    }

    public bool Equals(SemanticBackendProfile? other) =>
        other is not null
        && Capabilities.Equals(other.Capabilities)
        && supportedIrVersions.SequenceEqual(other.supportedIrVersions)
        && primitiveMappings.SequenceEqual(other.primitiveMappings)
        && MaximumIntegerBits == other.MaximumIntegerBits
        && MaximumDecimalPrecision == other.MaximumDecimalPrecision
        && MaximumDecimalScale == other.MaximumDecimalScale
        && exactNumberKinds.SequenceEqual(other.exactNumberKinds)
        && transformKinds.SequenceEqual(other.transformKinds)
        && exactnessModes.SequenceEqual(other.exactnessModes)
        && overflowPolicies.SequenceEqual(other.overflowPolicies)
        && roundingModes.SequenceEqual(other.roundingModes)
        && inversePolicies.SequenceEqual(other.inversePolicies)
        && compositionPolicies.SequenceEqual(other.compositionPolicies);

    public override bool Equals(object? obj) => Equals(obj as SemanticBackendProfile);

    public override int GetHashCode()
    {
        var profile = "--exact-numbers--\n" + string.Join("\n", exactNumberKinds)
            + "\n--transforms--\n" + string.Join("\n", transformKinds)
            + "\n--exactness--\n" + string.Join("\n", exactnessModes)
            + "\n--overflow--\n" + string.Join("\n", overflowPolicies)
            + "\n--rounding--\n" + string.Join("\n", roundingModes)
            + "\n--inverse--\n" + string.Join("\n", inversePolicies)
            + "\n--composition--\n" + string.Join("\n", compositionPolicies);
        return (Capabilities, string.Join("\n", supportedIrVersions), string.Join("\n", primitiveMappings), MaximumIntegerBits, MaximumDecimalPrecision, MaximumDecimalScale, profile).GetHashCode();
    }

    private static IEnumerable<SemanticExactNumberKind> InferExactNumberKinds(IEnumerable<KeyValuePair<SemanticPrimitiveKind, string>> mappings)
    {
        foreach (var mapping in mappings)
        {
            if (mapping.Key is >= SemanticPrimitiveKind.Int8 and <= SemanticPrimitiveKind.UInt64 or SemanticPrimitiveKind.BigInteger) yield return SemanticExactNumberKind.Integer;
            if (mapping.Key == SemanticPrimitiveKind.Decimal)
            {
                yield return SemanticExactNumberKind.Decimal;
                yield return SemanticExactNumberKind.Approximate;
            }

            if (mapping.Key == SemanticPrimitiveKind.Rational) yield return SemanticExactNumberKind.Rational;
        }
    }

    private static string[] Normalize(IEnumerable<string> values) => values.Distinct(StringComparer.Ordinal).OrderBy(static item => item, StringComparer.Ordinal).ToArray();

    private static bool Contains(string[] values, string value) => Array.BinarySearch(values, value, StringComparer.Ordinal) >= 0;
}

public interface ISemanticIrBackend : IGenerationBackend<SemanticIrModel>
{
    SemanticBackendProfile SemanticProfile { get; }
}

public abstract class SemanticIrBackend : ISemanticIrBackend
{
    protected SemanticIrBackend(SemanticBackendProfile semanticProfile)
    {
        SemanticProfile = semanticProfile ?? throw new ArgumentNullException(nameof(semanticProfile));
    }

    public SemanticBackendProfile SemanticProfile { get; }

    public BackendCapabilityProfile Capabilities => SemanticProfile.Capabilities;

    public IReadOnlyList<GeneratedArtifact> LowerAndEmit(
        SemanticDocument<SemanticIrModel> document,
        ICollection<GenerationDiagnostic> diagnostics,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!SemanticBackendNegotiator.Validate(document.Value, SemanticProfile, diagnostics)) return Array.Empty<GeneratedArtifact>();
        return EmitValidated(document.Value, diagnostics, cancellationToken);
    }

    protected abstract IReadOnlyList<GeneratedArtifact> EmitValidated(
        SemanticIrModel model,
        ICollection<GenerationDiagnostic> diagnostics,
        CancellationToken cancellationToken);
}
