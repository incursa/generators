namespace QuantityConversionPrototype;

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

public sealed class ConversionNotSupportedException : InvalidOperationException
{
    public ConversionNotSupportedException(string message)
        : base(message)
    {
    }
}
