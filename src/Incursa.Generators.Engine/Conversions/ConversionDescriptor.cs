namespace Incursa.Generators.Engine.Conversions;

public sealed class ConversionDescriptor<TUnit>
    where TUnit : notnull
{
    public ConversionDescriptor(string identity, TUnit source, TUnit target, ExactAffineTransform? transform, ConversionExactness exactness, string authorityIdentity, string sourceReference, bool invertible = true, bool composable = true, int authorityRank = 0, DateTimeOffset? effectiveFrom = null, DateTimeOffset? effectiveUntil = null, IEnumerable<string>? requiredContextKeys = null)
    {
        if (string.IsNullOrWhiteSpace(identity)) throw new ArgumentException("A descriptor identity is required.", nameof(identity));
        if (source is null) throw new ArgumentNullException(nameof(source));
        if (target is null) throw new ArgumentNullException(nameof(target));
        if (string.IsNullOrWhiteSpace(authorityIdentity)) throw new ArgumentException("An authority identity is required.", nameof(authorityIdentity));
        if (string.IsNullOrWhiteSpace(sourceReference)) throw new ArgumentException("A source reference is required.", nameof(sourceReference));
        if (authorityRank < 0) throw new ArgumentOutOfRangeException(nameof(authorityRank));
        if (effectiveFrom > effectiveUntil) throw new ArgumentException("The effective interval is inverted.", nameof(effectiveUntil));
        if (invertible && transform.HasValue && transform.Value.Scale.IsZero) throw new ArgumentException("An invertible descriptor cannot have a zero scale.", nameof(transform));

        Identity = identity;
        Source = source;
        Target = target;
        Transform = transform;
        Exactness = exactness;
        AuthorityIdentity = authorityIdentity;
        SourceReference = sourceReference;
        Invertible = invertible;
        Composable = composable;
        AuthorityRank = authorityRank;
        EffectiveFrom = effectiveFrom?.ToUniversalTime();
        EffectiveUntil = effectiveUntil?.ToUniversalTime();
        var keys = (requiredContextKeys ?? Array.Empty<string>()).OrderBy(static item => item, StringComparer.Ordinal).ToArray();
        if (keys.Any(static item => string.IsNullOrWhiteSpace(item))) throw new ArgumentException("Required context keys cannot be empty.", nameof(requiredContextKeys));
        RequiredContextKeys = Array.AsReadOnly(keys.Distinct(StringComparer.Ordinal).ToArray());
    }

    public string Identity { get; }
    public TUnit Source { get; }
    public TUnit Target { get; }
    public ExactAffineTransform? Transform { get; }
    public ConversionExactness Exactness { get; }
    public string AuthorityIdentity { get; }
    public string SourceReference { get; }
    public bool Invertible { get; }
    public bool Composable { get; }
    public int AuthorityRank { get; }
    public DateTimeOffset? EffectiveFrom { get; }
    public DateTimeOffset? EffectiveUntil { get; }
    public IReadOnlyList<string> RequiredContextKeys { get; }

    internal bool IsEffective(DateTimeOffset? effectiveAt)
    {
        if (!effectiveAt.HasValue) return !EffectiveFrom.HasValue && !EffectiveUntil.HasValue;
        var instant = effectiveAt.Value.ToUniversalTime();
        return (!EffectiveFrom.HasValue || instant >= EffectiveFrom.Value) && (!EffectiveUntil.HasValue || instant <= EffectiveUntil.Value);
    }
}
