namespace Incursa.Generators.Engine.Conversions;

using System.Numerics;

/// <summary>
/// Represents a normalized arbitrary-precision rational number.
/// </summary>
[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Auto)]
[System.Text.Json.Serialization.JsonConverter(typeof(ExactRationalJsonConverter))]
public readonly struct ExactRational : IEquatable<ExactRational>, IComparable<ExactRational>
{
    private static readonly BigInteger DecimalMaximumCoefficient = (BigInteger.One << 96) - BigInteger.One;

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

    public decimal Evaluate(decimal value) => (FromDecimal(value) * this).ToDecimal();

    internal static ExactRational FromDecimal(decimal value)
    {
        var bits = decimal.GetBits(value);
        var coefficient = new BigInteger((uint)bits[0])
            + (new BigInteger((uint)bits[1]) << 32)
            + (new BigInteger((uint)bits[2]) << 64);
        var scale = (bits[3] >> 16) & 0xff;
        if ((bits[3] & int.MinValue) != 0) coefficient = BigInteger.Negate(coefficient);
        return new ExactRational(coefficient, BigInteger.Pow(10, scale));
    }

    internal decimal ToDecimal()
    {
        var negative = Numerator.Sign < 0;
        var absoluteNumerator = BigInteger.Abs(Numerator);
        if (!absoluteNumerator.IsZero
            && (absoluteNumerator * BigInteger.Pow(10, 28)).CompareTo(Denominator) < 0)
        {
            throw new ConversionNumericFailureException(
                ConversionNumericFailureKind.Underflow,
                "The nonzero exact rational value is smaller than the decimal representation boundary.");
        }

        for (var scale = 28; scale >= 0; scale--)
        {
            var scaledNumerator = absoluteNumerator * BigInteger.Pow(10, scale);
            var coefficient = BigInteger.DivRem(scaledNumerator, Denominator, out var remainder);
            var midpointComparison = (remainder * 2).CompareTo(Denominator);
            if (midpointComparison > 0 || (midpointComparison == 0 && !coefficient.IsEven)) coefficient++;
            if (coefficient > DecimalMaximumCoefficient) continue;
            while (scale > 0 && (coefficient % 10).IsZero)
            {
                coefficient /= 10;
                scale--;
            }

            var low = unchecked((int)(uint)(coefficient & uint.MaxValue));
            var middle = unchecked((int)(uint)((coefficient >> 32) & uint.MaxValue));
            var high = unchecked((int)(uint)((coefficient >> 64) & uint.MaxValue));
            return new decimal(low, middle, high, negative, (byte)scale);
        }

        throw new OverflowException("The exact rational value is outside the decimal range.");
    }

    internal ExactRational Abs() => new(BigInteger.Abs(Numerator), Denominator);

    internal BigInteger RoundToInteger(ConversionRoundingMode mode)
    {
        var negative = Numerator.Sign < 0;
        var quotient = BigInteger.DivRem(BigInteger.Abs(Numerator), Denominator, out var remainder);
        if (remainder.IsZero) return negative ? BigInteger.Negate(quotient) : quotient;

        var increment = mode switch
        {
            ConversionRoundingMode.ToEven => (remainder * 2).CompareTo(Denominator) > 0
                || ((remainder * 2).Equals(Denominator) && !quotient.IsEven),
            ConversionRoundingMode.AwayFromZero => (remainder * 2).CompareTo(Denominator) >= 0,
            ConversionRoundingMode.TowardZero => false,
            ConversionRoundingMode.Floor => negative,
            ConversionRoundingMode.Ceiling => !negative,
            _ => throw new ArgumentOutOfRangeException(nameof(mode)),
        };
        if (increment) quotient++;
        return negative ? BigInteger.Negate(quotient) : quotient;
    }

    internal static ExactRational PowerOfTen(int exponent) => exponent >= 0
        ? new ExactRational(BigInteger.Pow(10, exponent), BigInteger.One)
        : new ExactRational(BigInteger.One, BigInteger.Pow(10, checked(-exponent)));

    public int CompareTo(ExactRational other) =>
        (Numerator * other.Denominator).CompareTo(other.Numerator * Denominator);

    public bool Equals(ExactRational other) =>
        Numerator.Equals(other.Numerator) && Denominator.Equals(other.Denominator);

    public override bool Equals(object? obj) => obj is ExactRational other && Equals(other);

    public override int GetHashCode() => (Numerator, Denominator).GetHashCode();

    public override string ToString() => FormattableString.Invariant($"{Numerator}/{Denominator}");

    public static bool operator ==(ExactRational left, ExactRational right) => left.Equals(right);

    public static bool operator !=(ExactRational left, ExactRational right) => !left.Equals(right);

    public static bool operator <(ExactRational left, ExactRational right) => left.CompareTo(right) < 0;

    public static bool operator <=(ExactRational left, ExactRational right) => left.CompareTo(right) <= 0;

    public static bool operator >(ExactRational left, ExactRational right) => left.CompareTo(right) > 0;

    public static bool operator >=(ExactRational left, ExactRational right) => left.CompareTo(right) >= 0;

    public static ExactRational operator +(ExactRational left, ExactRational right) =>
        new(
            (left.Numerator * right.Denominator) + (right.Numerator * left.Denominator),
            left.Denominator * right.Denominator);

    public static ExactRational operator -(ExactRational value) =>
        new(BigInteger.Negate(value.Numerator), value.Denominator);

    public static ExactRational operator -(ExactRational left, ExactRational right) => left + -right;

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
