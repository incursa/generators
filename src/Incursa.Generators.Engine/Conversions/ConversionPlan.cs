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
        var eliminatedQuantum = quantum.HasValue && quantum.Value.IsZero;
        if (eliminatedQuantum)
        {
            quantum = null;
        }

        if (exactValue.IsZero && Precision.LimitingSignificantDigits.HasValue)
        {
            return 0m;
        }

        var significantQuantum = PropagatedSignificantDigitQuantum(value, ref eliminatedQuantum);
        if (significantQuantum.HasValue
            && (!quantum.HasValue || significantQuantum.Value.CompareTo(quantum.Value) > 0))
        {
            quantum = significantQuantum;
        }

        if (!quantum.HasValue)
        {
            if (Precision.RoundingRequirement == ConversionRoundingRequirement.AtEvaluationBoundary
                && !eliminatedQuantum)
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

    private ExactRational? PropagatedSignificantDigitQuantum(decimal value, ref bool eliminatedQuantum)
    {
        var intermediate = ExactRational.FromDecimal(value);
        ExactRational? quantum = null;

        foreach (var step in Steps)
        {
            if (quantum.HasValue)
            {
                quantum *= step.Transform.Scale.Abs();
                if (quantum.Value.IsZero)
                {
                    quantum = null;
                    eliminatedQuantum = true;
                }
            }

            intermediate = (step.Transform.Scale * intermediate) + step.Transform.Offset;
            if (step.Exactness != ConversionExactness.Approximate
                || step.Precision.Kind != ConversionPrecisionKind.Stated
                || !step.Precision.SignificantDigits.HasValue
                || intermediate.IsZero)
            {
                continue;
            }

            var stepQuantum = SignificantDigitQuantum(intermediate, step.Precision.SignificantDigits.Value);
            if (!quantum.HasValue || stepQuantum.CompareTo(quantum.Value) > 0)
            {
                quantum = stepQuantum;
            }
        }

        return quantum;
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
