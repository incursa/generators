namespace QuantityConversionPrototype.Conversion;

using System.Numerics;

public interface IQuantityValue<TSelf, TUnit, TNumber>
    where TSelf : struct, IQuantityValue<TSelf, TUnit, TNumber>
    where TUnit : struct, IEquatable<TUnit>
    where TNumber : INumber<TNumber>
{
    TNumber Amount { get; }

    TUnit Unit { get; }

    static abstract TSelf Create(TNumber amount, TUnit unit);
}

public sealed record ConversionOptions
{
    public static ConversionOptions Default { get; } = new();

    public DateOnly? AsOf { get; init; }

    public IReadOnlyDictionary<string, object?> Context { get; init; } =
        new Dictionary<string, object?>(StringComparer.Ordinal);

    // Contextual callers supply a stable key only when the context can safely
    // participate in plan caching. Otherwise the plan is resolved per call.
    public string? ContextCacheKey { get; init; }

    public bool AllowApproximate { get; init; }
}

public sealed record ConversionStep(
    string DescriptorId,
    string From,
    string To,
    bool Reversed,
    bool Exact,
    string Source);

public sealed record ConversionTrace(IReadOnlyList<ConversionStep> Steps)
{
    public bool Exact => Steps.All(static step => step.Exact);
}

public sealed record ConversionResult<TQuantity>(TQuantity Value, ConversionTrace Trace);

public readonly record struct ConversionPair<TUnit>(TUnit From, TUnit To)
    where TUnit : struct, IEquatable<TUnit>;

public sealed record ConversionProfile<TUnit>(
    string Name,
    IReadOnlyList<ConversionPair<TUnit>> Pairs)
    where TUnit : struct, IEquatable<TUnit>;

public sealed class ConversionNotSupportedException : InvalidOperationException
{
    public ConversionNotSupportedException(string message)
        : base(message)
    {
    }
}
