namespace Incursa.Generators.Engine.Conversions;

// Internal numeric boundary failures are always created with a classified kind.
#pragma warning disable RCS1194
internal sealed class ConversionNumericFailureException : ArithmeticException
{
    public ConversionNumericFailureException(ConversionNumericFailureKind kind, string message)
        : base(message)
    {
        Kind = kind;
    }

    public ConversionNumericFailureKind Kind { get; }
}
#pragma warning restore RCS1194
