namespace Incursa.Generators.Engine.Conversions;

public sealed class ConversionPlan<TUnit>
    where TUnit : notnull
{
    internal ConversionPlan(string graphIdentity, string definitionSetIdentity, TUnit source, TUnit target, ExactAffineTransform transform, IReadOnlyList<ConversionStep<TUnit>> steps)
    {
        GraphIdentity = graphIdentity;
        DefinitionSetIdentity = definitionSetIdentity;
        Source = source;
        Target = target;
        Transform = transform;
        Steps = steps;
        Precision = ConversionPrecisionDisposition.Compile(steps);
    }

    public string GraphIdentity { get; }
    public string DefinitionSetIdentity { get; }
    public TUnit Source { get; }
    public TUnit Target { get; }
    public ExactAffineTransform Transform { get; }
    public IReadOnlyList<ConversionStep<TUnit>> Steps { get; }
    public ConversionPrecisionDisposition Precision { get; }
    public bool IsExact => Steps.All(static step => step.Exactness == ConversionExactness.Exact);
    public bool IsDerived => Steps.Count > 1 || Steps.Any(static step => step.Reversed);
    public IReadOnlyList<string> SourceDescriptorIdentities => Steps.Select(static step => step.DescriptorIdentity).ToArray();

    public decimal Evaluate(decimal value, ConversionEvaluationPolicy? evaluationPolicy = null)
    {
        evaluationPolicy ??= ConversionEvaluationPolicy.Unrounded;
        if (Precision.RoundingRequirement == ConversionRoundingRequirement.AtEvaluationBoundary
            && !evaluationPolicy.ApplyPrecisionRounding)
        {
            throw new ConversionNumericFailureException(
                ConversionNumericFailureKind.UnsupportedPrecision,
                "The plan requires an explicit evaluation-boundary rounding policy.");
        }

        var exactValue = Transform.EvaluateExact(value);
        if (!evaluationPolicy.ApplyPrecisionRounding || Precision.IsExact)
        {
            return exactValue.ToDecimal();
        }

        if (Precision.HasUnknownPrecision)
        {
            throw new ConversionNumericFailureException(
                ConversionNumericFailureKind.UnsupportedPrecision,
                "The plan contains approximate source facts without enough stated precision to round safely.");
        }

        var quantum = Precision.DecimalResolution;
        if (Precision.LimitingSignificantDigits.HasValue && !exactValue.IsZero)
        {
            var significantQuantum = SignificantDigitQuantum(exactValue, Precision.LimitingSignificantDigits.Value);
            if (!quantum.HasValue || significantQuantum.CompareTo(quantum.Value) > 0)
            {
                quantum = significantQuantum;
            }
        }

        if (!quantum.HasValue)
        {
            if (Precision.RoundingRequirement == ConversionRoundingRequirement.AtEvaluationBoundary)
            {
                throw new ConversionNumericFailureException(
                    ConversionNumericFailureKind.UnsupportedPrecision,
                    "The plan requires rounding but does not state a significant-digit or decimal-resolution boundary.");
            }

            return exactValue.ToDecimal();
        }

        var rounded = new ExactRational(
            (exactValue / quantum.Value).RoundToInteger(evaluationPolicy.RoundingMode),
            System.Numerics.BigInteger.One) * quantum.Value;
        return rounded.ToDecimal();
    }

    private static ExactRational SignificantDigitQuantum(ExactRational value, int significantDigits)
    {
        var absolute = value.Abs();
        var exponent = 0;
        if (absolute.CompareTo(ExactRational.One) >= 0)
        {
            while (absolute.CompareTo(ExactRational.PowerOfTen(exponent + 1)) >= 0) exponent++;
        }
        else
        {
            while (absolute.CompareTo(ExactRational.PowerOfTen(exponent)) < 0) exponent--;
        }

        return ExactRational.PowerOfTen(checked(exponent - significantDigits + 1));
    }
}
