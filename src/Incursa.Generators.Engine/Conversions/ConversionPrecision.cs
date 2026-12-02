namespace Incursa.Generators.Engine.Conversions;

/// <summary>
/// Describes source-stated numerical quality for one conversion relationship.
/// </summary>
public sealed class ConversionPrecision : IEquatable<ConversionPrecision>
{
    public ConversionPrecision(
        ConversionPrecisionKind kind,
        int? significantDigits = null,
        ExactRational? decimalResolution = null,
        ExactRational? absoluteUncertainty = null,
        ExactRational? relativeUncertainty = null,
        ConversionRoundingRequirement roundingRequirement = ConversionRoundingRequirement.None)
    {
        if (significantDigits <= 0) throw new ArgumentOutOfRangeException(nameof(significantDigits));
        ValidatePositive(decimalResolution, nameof(decimalResolution));
        ValidatePositive(absoluteUncertainty, nameof(absoluteUncertainty));
        ValidatePositive(relativeUncertainty, nameof(relativeUncertainty));

        var hasStatedValue = significantDigits.HasValue
            || decimalResolution.HasValue
            || absoluteUncertainty.HasValue
            || relativeUncertainty.HasValue
            || roundingRequirement != ConversionRoundingRequirement.None;
        if (kind == ConversionPrecisionKind.Stated && !hasStatedValue)
        {
            throw new ArgumentException("Stated precision requires at least one precision, uncertainty, or rounding value.", nameof(kind));
        }

        if (kind != ConversionPrecisionKind.Stated && hasStatedValue)
        {
            throw new ArgumentException("Exact and unknown precision cannot carry stated limitations.", nameof(kind));
        }

        Kind = kind;
        SignificantDigits = significantDigits;
        DecimalResolution = decimalResolution;
        AbsoluteUncertainty = absoluteUncertainty;
        RelativeUncertainty = relativeUncertainty;
        RoundingRequirement = roundingRequirement;
    }

    public static ConversionPrecision Exact { get; } = new(ConversionPrecisionKind.Exact);

    public static ConversionPrecision Unknown { get; } = new(ConversionPrecisionKind.Unknown);

    public ConversionPrecisionKind Kind { get; }

    public int? SignificantDigits { get; }

    public ExactRational? DecimalResolution { get; }

    public ExactRational? AbsoluteUncertainty { get; }

    public ExactRational? RelativeUncertainty { get; }

    public ConversionRoundingRequirement RoundingRequirement { get; }

    public bool Equals(ConversionPrecision? other) =>
        other is not null
        && Kind == other.Kind
        && SignificantDigits == other.SignificantDigits
        && Nullable.Equals(DecimalResolution, other.DecimalResolution)
        && Nullable.Equals(AbsoluteUncertainty, other.AbsoluteUncertainty)
        && Nullable.Equals(RelativeUncertainty, other.RelativeUncertainty)
        && RoundingRequirement == other.RoundingRequirement;

    public override bool Equals(object? obj) => Equals(obj as ConversionPrecision);

    public override int GetHashCode() => (Kind, SignificantDigits, DecimalResolution, AbsoluteUncertainty, RelativeUncertainty, RoundingRequirement).GetHashCode();

    private static void ValidatePositive(ExactRational? value, string parameterName)
    {
        if (value.HasValue && value.Value.Numerator.Sign <= 0)
        {
            throw new ArgumentOutOfRangeException(parameterName, "Precision and uncertainty values must be greater than zero.");
        }
    }
}
