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

        var boundary = CompileEvaluationBoundary(value);

        if (boundary.HasUnresolvedRoundingRequirement)
        {
            throw new ConversionNumericFailureException(
                ConversionNumericFailureKind.UnsupportedPrecision,
                "The plan requires rounding but does not state a significant-digit or decimal-resolution boundary.");
        }

        if (!boundary.Quantum.HasValue)
        {
            return exactValue.ToDecimal();
        }

        var rounded = new ExactRational(
            (exactValue / boundary.Quantum.Value).RoundToInteger(evaluationPolicy.RoundingMode),
            System.Numerics.BigInteger.One) * boundary.Quantum.Value;
        return rounded.ToDecimal();
    }

    private EvaluationBoundary CompileEvaluationBoundary(decimal value)
    {
        var intermediate = ExactRational.FromDecimal(value);
        ExactRational? resolution = null;
        ExactRational? significantQuantum = null;
        var unresolvedRounding = false;

        foreach (var step in Steps)
        {
            var absoluteScale = step.Transform.Scale.Abs();
            resolution = Multiply(resolution, absoluteScale);
            significantQuantum = Multiply(significantQuantum, absoluteScale);
            if (absoluteScale.IsZero)
            {
                resolution = null;
                significantQuantum = null;
                unresolvedRounding = false;
            }

            intermediate = (step.Transform.Scale * intermediate) + step.Transform.Offset;
            if (step.Exactness != ConversionExactness.Approximate
                || step.Precision.Kind != ConversionPrecisionKind.Stated)
            {
                continue;
            }

            var precision = step.Precision;
            var stepResolution = precision.DecimalResolution;
            if (stepResolution.HasValue && step.Reversed)
            {
                stepResolution *= absoluteScale;
            }

            resolution = Add(resolution, stepResolution);
            if (precision.SignificantDigits.HasValue && !intermediate.IsZero)
            {
                var stepQuantum = SignificantDigitQuantum(intermediate, precision.SignificantDigits.Value);
                if (!significantQuantum.HasValue || stepQuantum.CompareTo(significantQuantum.Value) > 0)
                {
                    significantQuantum = stepQuantum;
                }
            }

            if (precision.RoundingRequirement == ConversionRoundingRequirement.AtEvaluationBoundary
                && !precision.SignificantDigits.HasValue
                && !precision.DecimalResolution.HasValue)
            {
                unresolvedRounding = true;
            }
        }

        var quantum = resolution;
        if (significantQuantum.HasValue
            && (!quantum.HasValue || significantQuantum.Value.CompareTo(quantum.Value) > 0))
        {
            quantum = significantQuantum;
        }

        return new EvaluationBoundary(quantum, unresolvedRounding);
    }

    private static ExactRational? Add(ExactRational? left, ExactRational? right) =>
        left.HasValue && right.HasValue ? left.Value + right.Value : left ?? right;

    private static ExactRational? Multiply(ExactRational? value, ExactRational factor) =>
        value.HasValue ? value.Value * factor : null;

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

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Auto)]
    private readonly struct EvaluationBoundary
    {
        public EvaluationBoundary(ExactRational? quantum, bool hasUnresolvedRoundingRequirement)
        {
            Quantum = quantum;
            HasUnresolvedRoundingRequirement = hasUnresolvedRoundingRequirement;
        }

        public ExactRational? Quantum { get; }

        public bool HasUnresolvedRoundingRequirement { get; }
    }
}
