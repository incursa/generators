namespace Incursa.Generators.Engine.Conversions;

using System.Collections.ObjectModel;

public enum ConversionExactness
{
    Exact,
    Approximate,
}

public enum ConversionResolutionStatus
{
    Success,
    NoPath,
    AmbiguousPath,
    MissingContext,
}

public enum ConversionEvaluationStatus
{
    Success,
    NoPath,
    AmbiguousPath,
    MissingContext,
    NumericFailure,
}

public enum ContextTransformStatus
{
    Success,
    MissingContext,
    Inapplicable,
}

public sealed class ConversionContext
{
    private static readonly IReadOnlyDictionary<string, object?> EmptyValues =
        new ReadOnlyDictionary<string, object?>(new Dictionary<string, object?>(StringComparer.Ordinal));

    public ConversionContext(
        IReadOnlyDictionary<string, object?>? values = null,
        string? stableCacheIdentity = null)
    {
        if (values is null || values.Count == 0)
        {
            Values = EmptyValues;
        }
        else
        {
            var copy = new Dictionary<string, object?>(StringComparer.Ordinal);
            foreach (var pair in values)
            {
                if (string.IsNullOrWhiteSpace(pair.Key))
                {
                    throw new ArgumentException("Context keys cannot be empty.", nameof(values));
                }

                copy.Add(pair.Key, pair.Value);
            }

            Values = new ReadOnlyDictionary<string, object?>(copy);
        }

        StableCacheIdentity = string.IsNullOrWhiteSpace(stableCacheIdentity) ? null : stableCacheIdentity;
    }

    public static ConversionContext Empty { get; } = new();

    public IReadOnlyDictionary<string, object?> Values { get; }

    public string? StableCacheIdentity { get; }

    public bool TryGetValue(string key, out object? value) => Values.TryGetValue(key, out value);
}

public sealed class ConversionPolicy
{
    private readonly IReadOnlyDictionary<string, int> authorityRanks;
    private readonly IReadOnlyCollection<string> permittedAuthorities;

    public ConversionPolicy(
        bool allowApproximate = false,
        IEnumerable<string>? permittedAuthorities = null,
        IReadOnlyDictionary<string, int>? authorityRanks = null,
        string? identity = null)
    {
        AllowApproximate = allowApproximate;

        var authorities = (permittedAuthorities ?? Array.Empty<string>()).ToArray();
        if (authorities.Any(static item => string.IsNullOrWhiteSpace(item)))
        {
            throw new ArgumentException("Authority identities cannot be empty.", nameof(permittedAuthorities));
        }

        this.permittedAuthorities = Array.AsReadOnly(
            authorities.Distinct(StringComparer.Ordinal).OrderBy(static item => item, StringComparer.Ordinal).ToArray());

        var ranks = new SortedDictionary<string, int>(StringComparer.Ordinal);
        if (authorityRanks is not null)
        {
            foreach (var pair in authorityRanks)
            {
                if (string.IsNullOrWhiteSpace(pair.Key) || pair.Value < 0)
                {
                    throw new ArgumentException("Authority ranks require a nonempty identity and a nonnegative rank.", nameof(authorityRanks));
                }

                ranks.Add(pair.Key, pair.Value);
            }
        }

        this.authorityRanks = new ReadOnlyDictionary<string, int>(ranks);
        Identity = string.Concat(
            string.IsNullOrWhiteSpace(identity) ? "policy" : identity,
            "|",
            CreateIdentity());
    }

    public static ConversionPolicy ExactOnly { get; } = new();

    public bool AllowApproximate { get; }

    public string Identity { get; }

    public IReadOnlyCollection<string> PermittedAuthorities => permittedAuthorities;

    public IReadOnlyDictionary<string, int> AuthorityRanks => authorityRanks;

    internal bool Permits(string authorityIdentity) =>
        permittedAuthorities.Count == 0 || permittedAuthorities.Contains(authorityIdentity, StringComparer.Ordinal);

    internal int Rank(string authorityIdentity, int descriptorRank) =>
        authorityRanks.TryGetValue(authorityIdentity, out var rank) ? rank : descriptorRank;

    private string CreateIdentity()
    {
        var authorities = string.Join(",", permittedAuthorities);
        var ranks = string.Join(",", authorityRanks.Select(static pair => pair.Key + "=" + pair.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        return string.Concat(AllowApproximate ? "approx" : "exact", ";authorities=", authorities, ";ranks=", ranks);
    }
}

public sealed class ConversionOptions
{
    public ConversionOptions(
        ConversionPolicy? policy = null,
        DateTimeOffset? effectiveAt = null,
        ConversionContext? context = null)
    {
        Policy = policy ?? ConversionPolicy.ExactOnly;
        EffectiveAt = effectiveAt;
        Context = context ?? ConversionContext.Empty;
    }

    public static ConversionOptions Default { get; } = new();

    public ConversionPolicy Policy { get; }

    public DateTimeOffset? EffectiveAt { get; }

    public ConversionContext Context { get; }

    internal string SemanticIdentity => string.Concat(
        Policy.Identity,
        ";effectiveAt=",
        EffectiveAt?.ToUniversalTime().ToString("O", System.Globalization.CultureInfo.InvariantCulture) ?? "unbounded",
        ";context=",
        Context.StableCacheIdentity ?? "uncacheable");
}

public interface IConversionContextProvider<TUnit>
    where TUnit : notnull
{
    string? StableIdentity { get; }

    ContextTransformStatus TryResolveTransform(
        ConversionDescriptor<TUnit> descriptor,
        ConversionContext context,
        out ExactAffineTransform transform);
}

public sealed class ConversionDescriptor<TUnit>
    where TUnit : notnull
{
    public ConversionDescriptor(
        string identity,
        TUnit source,
        TUnit target,
        ExactAffineTransform? transform,
        ConversionExactness exactness,
        string authorityIdentity,
        string sourceReference,
        bool invertible = true,
        bool composable = true,
        int authorityRank = 0,
        DateTimeOffset? effectiveFrom = null,
        DateTimeOffset? effectiveUntil = null,
        IEnumerable<string>? requiredContextKeys = null)
    {
        if (string.IsNullOrWhiteSpace(identity)) throw new ArgumentException("A descriptor identity is required.", nameof(identity));
        if (source is null) throw new ArgumentNullException(nameof(source));
        if (target is null) throw new ArgumentNullException(nameof(target));
        if (string.IsNullOrWhiteSpace(authorityIdentity)) throw new ArgumentException("An authority identity is required.", nameof(authorityIdentity));
        if (string.IsNullOrWhiteSpace(sourceReference)) throw new ArgumentException("A source reference is required.", nameof(sourceReference));
        if (authorityRank < 0) throw new ArgumentOutOfRangeException(nameof(authorityRank));
        if (effectiveFrom > effectiveUntil) throw new ArgumentException("The effective interval is inverted.", nameof(effectiveUntil));
        if (invertible && transform.HasValue && transform.Value.Scale.IsZero)
        {
            throw new ArgumentException("An invertible descriptor cannot have a zero scale.", nameof(transform));
        }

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

        var keys = (requiredContextKeys ?? Array.Empty<string>())
            .OrderBy(static item => item, StringComparer.Ordinal)
            .ToArray();
        if (keys.Any(static item => string.IsNullOrWhiteSpace(item)))
        {
            throw new ArgumentException("Required context keys cannot be empty.", nameof(requiredContextKeys));
        }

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
        if (!effectiveAt.HasValue)
        {
            return !EffectiveFrom.HasValue && !EffectiveUntil.HasValue;
        }

        var instant = effectiveAt.Value.ToUniversalTime();
        return (!EffectiveFrom.HasValue || instant >= EffectiveFrom.Value)
            && (!EffectiveUntil.HasValue || instant <= EffectiveUntil.Value);
    }
}

public sealed class ConversionProfile<TUnit>
    where TUnit : notnull
{
    public ConversionProfile(string name, IEnumerable<ConversionPair<TUnit>> pairs)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("A profile name is required.", nameof(name));
        if (pairs is null) throw new ArgumentNullException(nameof(pairs));
        Name = name;
        Pairs = Array.AsReadOnly(pairs.ToArray());
    }

    public string Name { get; }

    public IReadOnlyList<ConversionPair<TUnit>> Pairs { get; }
}

[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Auto)]
public readonly struct ConversionPair<TUnit>
    where TUnit : notnull
{
    public ConversionPair(TUnit source, TUnit target)
    {
        if (source is null) throw new ArgumentNullException(nameof(source));
        if (target is null) throw new ArgumentNullException(nameof(target));
        Source = source;
        Target = target;
    }

    public TUnit Source { get; }

    public TUnit Target { get; }
}
