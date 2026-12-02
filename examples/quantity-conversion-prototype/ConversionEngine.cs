namespace QuantityConversionPrototype;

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

    public BigInteger Numerator { get; }

    public BigInteger Denominator { get; }

    public decimal Apply(decimal value) =>
        checked(value * (decimal)Numerator / (decimal)Denominator);

    public decimal ApplyInverse(decimal value) =>
        checked(value * (decimal)Denominator / (decimal)Numerator);
}

public sealed record ConversionDescriptor<TUnit>(
    string Id,
    TUnit From,
    TUnit To,
    Rational Scale,
    decimal Offset,
    bool Exact,
    bool Invertible,
    bool Composable,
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

    public decimal Apply(decimal value, bool reversed)
    {
        if (reversed)
        {
            if (!Invertible)
            {
                throw new ConversionNotSupportedException($"Conversion '{Id}' is not invertible.");
            }

            return Scale.ApplyInverse(checked(value - Offset));
        }

        return checked(Scale.Apply(value) + Offset);
    }
}

public sealed class QuantityConverter<TQuantity, TUnit>
    where TQuantity : struct, IQuantityValue<TQuantity, TUnit, decimal>
    where TUnit : struct, IEquatable<TUnit>
{
    private readonly IReadOnlyList<ConversionDescriptor<TUnit>> descriptors;

    public QuantityConverter(IReadOnlyList<ConversionDescriptor<TUnit>> descriptors)
    {
        this.descriptors = descriptors;
    }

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

        var path = Resolve(source.Unit, targetUnit, options);
        var amount = source.Amount;
        var steps = new List<ConversionStep>(path.Count);
        foreach (var edge in path)
        {
            amount = edge.Descriptor.Apply(amount, edge.Reversed);
            var from = edge.Reversed ? edge.Descriptor.To : edge.Descriptor.From;
            var to = edge.Reversed ? edge.Descriptor.From : edge.Descriptor.To;
            steps.Add(new ConversionStep(
                edge.Descriptor.Id,
                from.ToString() ?? string.Empty,
                to.ToString() ?? string.Empty,
                edge.Reversed,
                edge.Descriptor.Exact,
                edge.Descriptor.Source));
        }

        return new ConversionResult<TQuantity>(
            TQuantity.Create(amount, targetUnit),
            new ConversionTrace(steps));
    }

    private IReadOnlyList<ResolvedEdge> Resolve(
        TUnit source,
        TUnit target,
        ConversionOptions options)
    {
        var queue = new Queue<TUnit>();
        var visited = new HashSet<TUnit> { source };
        var previous = new Dictionary<TUnit, (TUnit Parent, ResolvedEdge Edge)>();
        queue.Enqueue(source);

        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            foreach (var edge in EdgesFrom(current, options))
            {
                var next = edge.Reversed ? edge.Descriptor.From : edge.Descriptor.To;
                if (!visited.Add(next))
                {
                    continue;
                }

                previous.Add(next, (current, edge));
                if (next.Equals(target))
                {
                    return Reconstruct(source, target, previous);
                }

                queue.Enqueue(next);
            }
        }

        throw new ConversionNotSupportedException(
            $"No permitted conversion path exists from '{source}' to '{target}'.");
    }

    private IEnumerable<ResolvedEdge> EdgesFrom(TUnit unit, ConversionOptions options)
    {
        foreach (var descriptor in descriptors)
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

    private static IReadOnlyList<ResolvedEdge> Reconstruct(
        TUnit source,
        TUnit target,
        IReadOnlyDictionary<TUnit, (TUnit Parent, ResolvedEdge Edge)> previous)
    {
        var result = new List<ResolvedEdge>();
        var current = target;
        while (!current.Equals(source))
        {
            var item = previous[current];
            result.Add(item.Edge);
            current = item.Parent;
        }

        result.Reverse();
        if (result.Count > 1 && result.Any(static edge => !edge.Descriptor.Composable))
        {
            throw new ConversionNotSupportedException(
                "The only available route contains a conversion that cannot be composed.");
        }

        return result;
    }

    private readonly record struct ResolvedEdge(
        ConversionDescriptor<TUnit> Descriptor,
        bool Reversed);
}
