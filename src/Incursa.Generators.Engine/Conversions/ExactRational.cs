namespace Incursa.Generators.Engine.Conversions;

using System.Numerics;

/// <summary>
/// Represents a normalized arbitrary-precision rational number.
/// </summary>
[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Auto)]
public readonly struct ExactRational : IEquatable<ExactRational>
{
    private readonly BigInteger denominator;
    private readonly BigInteger numerator;

    public ExactRational(BigInteger numerator, BigInteger denominator)
    {
        if (denominator.IsZero)
        {
            throw new ArgumentOutOfRangeException(nameof(denominator), "The denominator cannot be zero.");
        }

        if (denominator.Sign < 0)
        {
            numerator = BigInteger.Negate(numerator);
            denominator = BigInteger.Negate(denominator);
        }

        var divisor = BigInteger.GreatestCommonDivisor(BigInteger.Abs(numerator), denominator);
        this.numerator = numerator / divisor;
        this.denominator = denominator / divisor;
    }

    public static ExactRational Zero { get; } = new(BigInteger.Zero, BigInteger.One);

    public static ExactRational One { get; } = new(BigInteger.One, BigInteger.One);

    public BigInteger Numerator => numerator;

    public BigInteger Denominator => denominator.IsZero ? BigInteger.One : denominator;

    public bool IsZero => Numerator.IsZero;

    public decimal Evaluate(decimal value)
    {
        checked
        {
            return (value * (decimal)Numerator) / (decimal)Denominator;
        }
    }

    public bool Equals(ExactRational other) =>
        Numerator.Equals(other.Numerator) && Denominator.Equals(other.Denominator);

    public override bool Equals(object? obj) => obj is ExactRational other && Equals(other);

    public override int GetHashCode() => (Numerator, Denominator).GetHashCode();

    public override string ToString() => FormattableString.Invariant($"{Numerator}/{Denominator}");

    public static bool operator ==(ExactRational left, ExactRational right) => left.Equals(right);

    public static bool operator !=(ExactRational left, ExactRational right) => !left.Equals(right);

    public static ExactRational operator +(ExactRational left, ExactRational right) =>
        new(
            (left.Numerator * right.Denominator) + (right.Numerator * left.Denominator),
            left.Denominator * right.Denominator);

    public static ExactRational operator -(ExactRational value) =>
        new(BigInteger.Negate(value.Numerator), value.Denominator);

    public static ExactRational operator *(ExactRational left, ExactRational right) =>
        new(left.Numerator * right.Numerator, left.Denominator * right.Denominator);

    public static ExactRational operator /(ExactRational left, ExactRational right)
    {
        if (right.Numerator.IsZero)
        {
            throw new DivideByZeroException();
        }

        return new ExactRational(
            left.Numerator * right.Denominator,
            left.Denominator * right.Numerator);
    }
}
