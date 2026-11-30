namespace Incursa.Generators.Engine;

public sealed class SemanticBackendProfile : IEquatable<SemanticBackendProfile>
{
    private readonly string[] supportedIrVersions;
    private readonly KeyValuePair<SemanticPrimitiveKind, string>[] primitiveMappings;

    public SemanticBackendProfile(
        BackendCapabilityProfile capabilities,
        IEnumerable<string> supportedIrVersions,
        IEnumerable<KeyValuePair<SemanticPrimitiveKind, string>> primitiveMappings,
        int? maximumIntegerBits = null,
        int? maximumDecimalPrecision = null,
        int? maximumDecimalScale = null)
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
    }

    public BackendCapabilityProfile Capabilities { get; }

    public IReadOnlyList<string> SupportedIrVersions => supportedIrVersions;

    public IReadOnlyDictionary<SemanticPrimitiveKind, string> PrimitiveMappings =>
        new System.Collections.ObjectModel.ReadOnlyDictionary<SemanticPrimitiveKind, string>(
            primitiveMappings.ToDictionary(static item => item.Key, static item => item.Value));

    public int? MaximumIntegerBits { get; }

    public int? MaximumDecimalPrecision { get; }

    public int? MaximumDecimalScale { get; }

    public bool SupportsIr(string version) => Array.BinarySearch(supportedIrVersions, version, StringComparer.Ordinal) >= 0;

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
        && MaximumDecimalScale == other.MaximumDecimalScale;

    public override bool Equals(object? obj) => Equals(obj as SemanticBackendProfile);

    public override int GetHashCode() => (Capabilities, string.Join("\n", supportedIrVersions), string.Join("\n", primitiveMappings), MaximumIntegerBits, MaximumDecimalPrecision, MaximumDecimalScale).GetHashCode();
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
