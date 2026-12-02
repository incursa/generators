namespace Incursa.Generators.Engine.Conversions;

/// <summary>
/// Summarizes the conservative numerical-quality contract of a compiled plan.
/// </summary>
public sealed class ConversionPrecisionDisposition
{
    // The aggregation loop is kept together so the propagation order remains auditable.
#pragma warning disable MA0051
    internal static ConversionPrecisionDisposition Compile<TUnit>(IReadOnlyList<ConversionStep<TUnit>> steps)
        where TUnit : notnull
    {
        var hasApproximate = false;
        var hasUnknown = false;
        var hasRelative = false;
        var sawAffineOffset = false;
        var relativeUnsupported = false;
        var unboundedReciprocal = false;
        int? significantDigits = null;
        ExactRational? resolution = null;
        ExactRational? absoluteUncertainty = null;
        ExactRational? relativeUncertainty = null;
        var rounding = ConversionRoundingRequirement.None;

        foreach (var step in steps)
        {
            var absoluteScale = step.Transform.Scale.Abs();
            if (absoluteScale.IsZero)
            {
                significantDigits = null;
                resolution = null;
                absoluteUncertainty = null;
                relativeUncertainty = null;
                rounding = ConversionRoundingRequirement.None;
                hasRelative = false;
                sawAffineOffset = false;
                relativeUnsupported = false;
                unboundedReciprocal = false;
            }
            else
            {
                resolution = Multiply(resolution, absoluteScale);
                absoluteUncertainty = Multiply(absoluteUncertainty, absoluteScale);
            }

            if (!absoluteScale.IsZero && !step.Transform.Offset.IsZero) sawAffineOffset = true;

            if (step.Exactness != ConversionExactness.Approximate) continue;
            hasApproximate = true;
            var precision = step.Precision;
            if (precision.Kind == ConversionPrecisionKind.Unknown)
            {
                hasUnknown = true;
                continue;
            }

            significantDigits = Minimum(significantDigits, precision.SignificantDigits);
            var stepResolution = MapAbsoluteForDirection(precision.DecimalResolution, absoluteScale, step.Reversed);
            var stepAbsolute = MapAbsoluteForDirection(precision.AbsoluteUncertainty, absoluteScale, step.Reversed);
            resolution = Add(resolution, stepResolution);
            rounding = (ConversionRoundingRequirement)Math.Max((int)rounding, (int)precision.RoundingRequirement);

            if (precision.RelativeUncertainty.HasValue)
            {
                hasRelative = true;
                var stepRelative = precision.RelativeUncertainty.Value;
                var stepRelativeSupported = true;
                if (step.Reversed)
                {
                    if (stepRelative.CompareTo(ExactRational.One) >= 0)
                    {
                        relativeUnsupported = true;
                        unboundedReciprocal = true;
                        stepRelativeSupported = false;
                    }
                    else
                    {
                        stepRelative /= ExactRational.One - stepRelative;
                    }
                }

                if (stepRelativeSupported)
                {
                    absoluteUncertainty = Multiply(absoluteUncertainty, ExactRational.One + stepRelative);
                    relativeUncertainty = relativeUncertainty.HasValue
                        ? ((ExactRational.One + relativeUncertainty.Value) * (ExactRational.One + stepRelative)) - ExactRational.One
                        : stepRelative;
                }
            }

            absoluteUncertainty = Add(absoluteUncertainty, stepAbsolute);
        }

        if (hasRelative && sawAffineOffset) relativeUnsupported = true;
        if (relativeUnsupported) relativeUncertainty = null;
        if (unboundedReciprocal) absoluteUncertainty = null;

        return new ConversionPrecisionDisposition(
            !hasApproximate ? ConversionPrecisionKind.Exact : hasUnknown ? ConversionPrecisionKind.Unknown : ConversionPrecisionKind.Stated,
            significantDigits,
            resolution,
            absoluteUncertainty,
            relativeUncertainty,
            rounding,
            relativeUnsupported);
    }
#pragma warning restore MA0051

    internal ConversionPrecisionDisposition(
        ConversionPrecisionKind kind,
        int? limitingSignificantDigits,
        ExactRational? decimalResolution,
        ExactRational? absoluteUncertainty,
        ExactRational? relativeUncertainty,
        ConversionRoundingRequirement roundingRequirement,
        bool relativeUncertaintyUnsupported)
    {
        Kind = kind;
        LimitingSignificantDigits = limitingSignificantDigits;
        DecimalResolution = decimalResolution;
        AbsoluteUncertainty = absoluteUncertainty;
        RelativeUncertainty = relativeUncertainty;
        RoundingRequirement = roundingRequirement;
        RelativeUncertaintyUnsupported = relativeUncertaintyUnsupported;
    }

    public ConversionPrecisionKind Kind { get; }

    public int? LimitingSignificantDigits { get; }

    public ExactRational? DecimalResolution { get; }

    public ExactRational? AbsoluteUncertainty { get; }

    public ExactRational? RelativeUncertainty { get; }

    public ConversionRoundingRequirement RoundingRequirement { get; }

    public bool RelativeUncertaintyUnsupported { get; }

    public bool IsExact => Kind == ConversionPrecisionKind.Exact;

    public bool HasUnknownPrecision => Kind == ConversionPrecisionKind.Unknown;

    internal bool IsEquivalentTo(ConversionPrecisionDisposition other) =>
        Kind == other.Kind
        && LimitingSignificantDigits == other.LimitingSignificantDigits
        && Nullable.Equals(DecimalResolution, other.DecimalResolution)
        && Nullable.Equals(AbsoluteUncertainty, other.AbsoluteUncertainty)
        && Nullable.Equals(RelativeUncertainty, other.RelativeUncertainty)
        && RoundingRequirement == other.RoundingRequirement
        && RelativeUncertaintyUnsupported == other.RelativeUncertaintyUnsupported;

    private static int? Minimum(int? left, int? right) => left.HasValue && right.HasValue
        ? Math.Min(left.Value, right.Value)
        : left ?? right;

    private static ExactRational? Add(ExactRational? left, ExactRational? right) => left.HasValue && right.HasValue
        ? left.Value + right.Value
        : left ?? right;

    private static ExactRational? Multiply(ExactRational? value, ExactRational factor) => value.HasValue
        ? value.Value * factor
        : null;

    private static ExactRational? MapAbsoluteForDirection(ExactRational? value, ExactRational absoluteScale, bool reversed) =>
        value.HasValue && reversed ? value.Value * absoluteScale : value;
}
