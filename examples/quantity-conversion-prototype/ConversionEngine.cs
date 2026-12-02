namespace QuantityConversionPrototype.Conversion;

using System.Collections.Concurrent;
using System.Numerics;

public readonly record struct Rational
{
    public Rational(BigInteger numerator, BigInteger denominator)
    {
        if (denominator.IsZero)
        {
            throw new ArgumentOutOfRangeException(nameof(denominator));
        }

        if (denominator.Sign < 0)
        {
            numerator = -numerator;
            denominator = -denominator;
        }

        var divisor = BigInteger.GreatestCommonDivisor(BigInteger.Abs(numerator), denominator);
        Numerator = numerator / divisor;
        Denominator = denominator / divisor;
    }

    public static Rational Zero { get; } = new(0, 1);

    public static Rational One { get; } = new(1, 1);

    public BigInteger Numerator { get; }

    public BigInteger Denominator { get; }

    public decimal Apply(decimal value) =>
        checked(value * (decimal)Numerator / (decimal)Denominator);

    public static Rational operator +(Rational left, Rational right) =>
        new(
            (left.Numerator * right.Denominator) + (right.Numerator * left.Denominator),
            left.Denominator * right.Denominator);

    public static Rational operator -(Rational value) =>
        new(-value.Numerator, value.Denominator);

    public static Rational operator *(Rational left, Rational right) =>
        new(left.Numerator * right.Numerator, left.Denominator * right.Denominator);

    public static Rational operator /(Rational left, Rational right) =>
        new(left.Numerator * right.Denominator, left.Denominator * right.Numerator);
}

public readonly record struct AffineTransform(Rational Scale, Rational Offset)
{
    public static AffineTransform Identity { get; } = new(Rational.One, Rational.Zero);

    public decimal Apply(decimal value) => checked(Scale.Apply(value) + Offset.Apply(1m));

    public AffineTransform Then(AffineTransform next) =>
        new(next.Scale * Scale, (next.Scale * Offset) + next.Offset);

    public AffineTransform Invert() =>
        new(Rational.One / Scale, -Offset / Scale);
}

public sealed record ConversionDescriptor<TUnit>(
    string Id,
    TUnit From,
    TUnit To,
    AffineTransform Transform,
    bool Exact,
    bool Invertible,
    bool Composable,
    int AuthorityRank,
    DateOnly? EffectiveFrom,
    DateOnly? EffectiveUntil,
    string Source)
    where TUnit : struct, IEquatable<TUnit>
{
    public bool IsEffective(DateOnly? asOf)
    {
        if (asOf is null)
        {
            return EffectiveFrom is null && EffectiveUntil is null;
        }

        return (EffectiveFrom is null || asOf >= EffectiveFrom)
            && (EffectiveUntil is null || asOf <= EffectiveUntil);
    }
}

public sealed record ConversionPlan<TUnit>(
    TUnit From,
    TUnit To,
    AffineTransform Transform,
    IReadOnlyList<ConversionStep> Steps)
    where TUnit : struct, IEquatable<TUnit>
{
    public bool Exact => Steps.All(static step => step.Exact);

    public bool IsDerived => Steps.Count > 1 || Steps.Any(static step => step.Reversed);
}

public sealed class ConversionEnvironment<TQuantity, TUnit>
    where TQuantity : struct, IQuantityValue<TQuantity, TUnit, decimal>
    where TUnit : struct, IEquatable<TUnit>
{
    private readonly IReadOnlyList<ConversionDescriptor<TUnit>> descriptors;
    private readonly ConcurrentDictionary<PlanKey, Lazy<ConversionPlan<TUnit>>> plans = new();

    private ConversionEnvironment(IReadOnlyList<ConversionDescriptor<TUnit>> descriptors)
    {
        this.descriptors = descriptors;
    }

    public int CachedPlanCount => plans.Count;

    public static ConversionEnvironment<TQuantity, TUnit> Create(
        IReadOnlyList<ConversionDescriptor<TUnit>> definitions) =>
        new(definitions);

    public TQuantity Convert(
        TQuantity source,
        TUnit targetUnit,
        ConversionOptions? options = null) =>
        ConvertDetailed(source, targetUnit, options).Value;

    public ConversionResult<TQuantity> ConvertDetailed(
        TQuantity source,
        TUnit targetUnit,
        ConversionOptions? options = null)
    {
        options ??= ConversionOptions.Default;
        if (source.Unit.Equals(targetUnit))
        {
            return new ConversionResult<TQuantity>(source, new ConversionTrace([]));
        }

        var plan = ResolvePlan(source.Unit, targetUnit, options);
        return new ConversionResult<TQuantity>(
            TQuantity.Create(plan.Transform.Apply(source.Amount), targetUnit),
            new ConversionTrace(plan.Steps));
    }

    public ConversionPlan<TUnit> ResolvePlan(
        TUnit source,
        TUnit target,
        ConversionOptions? options = null)
    {
        options ??= ConversionOptions.Default;
        if (source.Equals(target))
        {
            return new ConversionPlan<TUnit>(source, target, AffineTransform.Identity, []);
        }

        if (options.Context.Count > 0 && options.ContextCacheKey is null)
        {
            return FindPlan(source, target, options);
        }

        var key = new PlanKey(
            source,
            target,
            options.AsOf,
            options.ContextCacheKey,
            options.AllowApproximate);
        return plans.GetOrAdd(
            key,
            _ => new Lazy<ConversionPlan<TUnit>>(
                () => FindPlan(source, target, options),
                LazyThreadSafetyMode.ExecutionAndPublication)).Value;
    }

    public void Precompute(
        ConversionProfile<TUnit> profile,
        ConversionOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(profile);
        foreach (var pair in profile.Pairs)
        {
            _ = ResolvePlan(pair.From, pair.To, options);
        }
    }

    private ConversionPlan<TUnit> FindPlan(
        TUnit source,
        TUnit target,
        ConversionOptions options)
    {
        var queue = new PriorityQueue<PathState, PathCost>();
        var best = new Dictionary<TUnit, PathCost>();
        var initial = new PathState(source, AffineTransform.Identity, [], true);
        var initialCost = PathCost.Empty;
        queue.Enqueue(initial, initialCost);
        best[source] = initialCost;

        while (queue.TryDequeue(out var current, out var currentCost))
        {
            if (best.TryGetValue(current.Unit, out var known) && currentCost.CompareTo(known) > 0)
            {
                continue;
            }

            if (current.Unit.Equals(target))
            {
                return new ConversionPlan<TUnit>(source, target, current.Transform, current.Steps);
            }

            foreach (var edge in EdgesFrom(current.Unit, options))
            {
                var next = edge.Reversed ? edge.Descriptor.From : edge.Descriptor.To;
                if ((!current.CanContinue || !edge.Descriptor.Composable) && !next.Equals(target))
                {
                    continue;
                }

                var nextCost = currentCost.Add(edge);
                if (best.TryGetValue(next, out known) && nextCost.CompareTo(known) >= 0)
                {
                    continue;
                }

                var transform = edge.Reversed
                    ? edge.Descriptor.Transform.Invert()
                    : edge.Descriptor.Transform;
                var steps = new List<ConversionStep>(current.Steps)
                {
                    new(
                        edge.Descriptor.Id,
                        current.Unit.ToString() ?? string.Empty,
                        next.ToString() ?? string.Empty,
                        edge.Reversed,
                        edge.Descriptor.Exact,
                        edge.Descriptor.Source)
                };
                best[next] = nextCost;
                queue.Enqueue(
                    new PathState(
                        next,
                        current.Transform.Then(transform),
                        steps,
                        current.CanContinue && edge.Descriptor.Composable),
                    nextCost);
            }
        }

        throw new ConversionNotSupportedException(
            $"No permitted conversion path exists from '{source}' to '{target}'.");
    }

    private IEnumerable<ResolvedEdge> EdgesFrom(TUnit unit, ConversionOptions options)
    {
        foreach (var descriptor in descriptors.OrderBy(static item => item.Id, StringComparer.Ordinal))
        {
            if (!descriptor.IsEffective(options.AsOf)
                || (!descriptor.Exact && !options.AllowApproximate))
            {
                continue;
            }

            if (descriptor.From.Equals(unit))
            {
                yield return new ResolvedEdge(descriptor, false);
            }

            if (descriptor.Invertible && descriptor.To.Equals(unit))
            {
                yield return new ResolvedEdge(descriptor, true);
            }
        }
    }

    private readonly record struct PlanKey(
        TUnit From,
        TUnit To,
        DateOnly? AsOf,
        string? ContextCacheKey,
        bool AllowApproximate);

    private sealed record PathState(
        TUnit Unit,
        AffineTransform Transform,
        IReadOnlyList<ConversionStep> Steps,
        bool CanContinue);

    private readonly record struct ResolvedEdge(
        ConversionDescriptor<TUnit> Descriptor,
        bool Reversed);

    private readonly record struct PathCost(
        int ApproximateEdges,
        int AuthorityPenalty,
        int Hops,
        string StablePath) : IComparable<PathCost>
    {
        public static PathCost Empty { get; } = new(0, 0, 0, string.Empty);

        public static bool operator <(PathCost left, PathCost right) =>
            left.CompareTo(right) < 0;

        public static bool operator >(PathCost left, PathCost right) =>
            left.CompareTo(right) > 0;

        public static bool operator <=(PathCost left, PathCost right) =>
            left.CompareTo(right) <= 0;

        public static bool operator >=(PathCost left, PathCost right) =>
            left.CompareTo(right) >= 0;

        public PathCost Add(ResolvedEdge edge) =>
            new(
                ApproximateEdges + (edge.Descriptor.Exact ? 0 : 1),
                checked(AuthorityPenalty + edge.Descriptor.AuthorityRank),
                checked(Hops + 1),
                string.Concat(
                    StablePath,
                    StablePath.Length == 0 ? string.Empty : "|",
                    edge.Reversed ? "~" : string.Empty,
                    edge.Descriptor.Id));

        public int CompareTo(PathCost other)
        {
            var comparison = ApproximateEdges.CompareTo(other.ApproximateEdges);
            if (comparison != 0) return comparison;
            comparison = AuthorityPenalty.CompareTo(other.AuthorityPenalty);
            if (comparison != 0) return comparison;
            comparison = Hops.CompareTo(other.Hops);
            if (comparison != 0) return comparison;
            return string.CompareOrdinal(StablePath, other.StablePath);
        }
    }
}
