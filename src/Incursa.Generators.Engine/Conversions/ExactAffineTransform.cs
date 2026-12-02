namespace Incursa.Generators.Engine.Conversions;

/// <summary>
/// Represents the exact affine function <c>y = (scale * x) + offset</c>.
/// </summary>
[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Auto)]
public readonly struct ExactAffineTransform : IEquatable<ExactAffineTransform>
{
    public ExactAffineTransform(ExactRational scale, ExactRational offset)
    {
        Scale = scale;
        Offset = offset;
    }

    public static ExactAffineTransform Identity { get; } = new(ExactRational.One, ExactRational.Zero);

    public ExactRational Scale { get; }

    public ExactRational Offset { get; }

    public decimal Evaluate(decimal value) => EvaluateExact(value).ToDecimal();

    internal ExactRational EvaluateExact(decimal value) =>
        (Scale * ExactRational.FromDecimal(value)) + Offset;

    public ExactAffineTransform Then(ExactAffineTransform next) =>
        new(next.Scale * Scale, (next.Scale * Offset) + next.Offset);

    public ExactAffineTransform Invert()
    {
        if (Scale.IsZero)
        {
            throw new InvalidOperationException("An affine transform with a zero scale is not invertible.");
        }

        return new ExactAffineTransform(ExactRational.One / Scale, -Offset / Scale);
    }

    public bool Equals(ExactAffineTransform other) =>
        Scale.Equals(other.Scale) && Offset.Equals(other.Offset);

    public override bool Equals(object? obj) => obj is ExactAffineTransform other && Equals(other);

    public override int GetHashCode() => (Scale, Offset).GetHashCode();

    public override string ToString() => FormattableString.Invariant($"({Scale} * x) + {Offset}");

    public static bool operator ==(ExactAffineTransform left, ExactAffineTransform right) => left.Equals(right);

    public static bool operator !=(ExactAffineTransform left, ExactAffineTransform right) => !left.Equals(right);
}
