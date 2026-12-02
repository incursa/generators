namespace Incursa.Generators.Tests;

using System.Numerics;
using System.Text.Json;
using Incursa.Generators.Engine.Conversions;

public sealed class ConversionPrecisionTests
{
    [Fact]
    public void Rational_normalization_and_inverse_are_exact_across_signed_inputs()
    {
        for (var numerator = -12; numerator <= 12; numerator++)
        {
            for (var denominator = 1; denominator <= 12; denominator++)
            {
                var value = new ExactRational(numerator, -denominator);

                value.Denominator.Sign.ShouldBe(1);
                BigInteger.GreatestCommonDivisor(BigInteger.Abs(value.Numerator), value.Denominator).ShouldBe(BigInteger.One);
                if (numerator != 0)
                {
                    (value * (ExactRational.One / value)).ShouldBe(ExactRational.One);
                }
            }
        }
    }

    [Fact]
    public void Exact_definition_and_affine_composition_do_not_lose_decimal_precision()
    {
        var poundsToKilograms = new ExactRational(45359237, 100000000);
        var environment = Environment(Descriptor("lb-kg", Unit.A, Unit.B, poundsToKilograms));

        var plan = environment.Resolve(Unit.A, Unit.B);

        plan.IsExact.ShouldBeTrue();
        plan.Precision.IsExact.ShouldBeTrue();
        plan.Transform.Scale.ShouldBe(poundsToKilograms);
        environment.Convert(1m, Unit.A, Unit.B).ShouldBe(0.45359237m);
    }

    [Fact]
    public void Terminating_and_nonterminating_rationals_round_only_at_decimal_evaluation()
    {
        new ExactRational(1, 8).Evaluate(1m).ShouldBe(0.125m);
        new ExactRational(1, 3).Evaluate(1m).ShouldBe(0.3333333333333333333333333333m);
        new ExactRational(-1, 3).Evaluate(1m).ShouldBe(-0.3333333333333333333333333333m);
        new ExactRational(1, 3).Evaluate(0m).ShouldBe(0m);
    }

    [Fact]
    public void Approximate_metadata_propagates_conservatively_through_a_longer_plan()
    {
        var first = new ConversionPrecision(
            ConversionPrecisionKind.Stated,
            significantDigits: 6,
            decimalResolution: Rational(1, 1000),
            absoluteUncertainty: Rational(1, 100),
            relativeUncertainty: Rational(1, 1000));
        var second = new ConversionPrecision(
            ConversionPrecisionKind.Stated,
            significantDigits: 4,
            absoluteUncertainty: Rational(1, 50),
            relativeUncertainty: Rational(1, 500));
        var environment = Environment(
            Descriptor("a-b", Unit.A, Unit.B, Rational(2), ConversionExactness.Approximate, first),
            Descriptor("b-c", Unit.B, Unit.C, Rational(3), ConversionExactness.Approximate, second),
            Descriptor("c-d", Unit.C, Unit.D, Rational(5)));
        var options = new ConversionOptions(new ConversionPolicy(allowApproximate: true));

        var precision = environment.Resolve(Unit.A, Unit.D, options).Precision;

        precision.Kind.ShouldBe(ConversionPrecisionKind.Stated);
        precision.LimitingSignificantDigits.ShouldBe(4);
        precision.DecimalResolution.ShouldBe(Rational(15, 1000));
        precision.AbsoluteUncertainty.ShouldBe(Rational(1, 4));
        precision.RelativeUncertainty.ShouldBe(Rational(1501, 500000));
    }

    [Fact]
    public void Reverse_edges_conservatively_map_absolute_and_relative_uncertainty()
    {
        var precision = new ConversionPrecision(
            ConversionPrecisionKind.Stated,
            absoluteUncertainty: Rational(1, 10),
            relativeUncertainty: Rational(1, 10));
        var environment = Environment(Descriptor("a-b", Unit.A, Unit.B, Rational(2), ConversionExactness.Approximate, precision));
        var options = new ConversionOptions(new ConversionPolicy(allowApproximate: true));

        var reversed = environment.Resolve(Unit.B, Unit.A, options).Precision;

        reversed.AbsoluteUncertainty.ShouldBe(Rational(1, 20));
        reversed.RelativeUncertainty.ShouldBe(Rational(1, 9));
        reversed.Kind.ShouldBe(ConversionPrecisionKind.Stated);
    }

    [Fact]
    public void Relative_uncertainty_is_not_claimed_for_affine_paths()
    {
        var precision = new ConversionPrecision(
            ConversionPrecisionKind.Stated,
            relativeUncertainty: Rational(1, 100));
        var descriptor = new ConversionDescriptor<Unit>(
            "affine",
            Unit.A,
            Unit.B,
            new ExactAffineTransform(Rational(2), Rational(5)),
            ConversionExactness.Approximate,
            precision,
            "authority",
            "source");
        var options = new ConversionOptions(new ConversionPolicy(allowApproximate: true));

        var disposition = Environment(descriptor).Resolve(Unit.A, Unit.B, options).Precision;

        disposition.RelativeUncertainty.ShouldBeNull();
        disposition.RelativeUncertaintyUnsupported.ShouldBeTrue();
    }

    [Fact]
    public void Explicit_rounding_modes_apply_only_at_the_evaluation_boundary()
    {
        var precision = new ConversionPrecision(
            ConversionPrecisionKind.Stated,
            decimalResolution: Rational(1, 10),
            roundingRequirement: ConversionRoundingRequirement.AtEvaluationBoundary);
        var environment = Environment(Descriptor("rounded", Unit.A, Unit.B, ExactRational.One, ConversionExactness.Approximate, precision));

        environment.TryConvert(1.25m, Unit.A, Unit.B, Options()).NumericFailureKind.ShouldBe(ConversionNumericFailureKind.UnsupportedPrecision);
        environment.Convert(1.25m, Unit.A, Unit.B, Rounded(ConversionRoundingMode.ToEven)).ShouldBe(1.2m);
        environment.Convert(1.25m, Unit.A, Unit.B, Rounded(ConversionRoundingMode.AwayFromZero)).ShouldBe(1.3m);
        environment.Convert(-1.29m, Unit.A, Unit.B, Rounded(ConversionRoundingMode.TowardZero)).ShouldBe(-1.2m);
        environment.Convert(-1.25m, Unit.A, Unit.B, Rounded(ConversionRoundingMode.Floor)).ShouldBe(-1.3m);
        environment.Convert(-1.25m, Unit.A, Unit.B, Rounded(ConversionRoundingMode.Ceiling)).ShouldBe(-1.2m);
        environment.Convert(0m, Unit.A, Unit.B, Rounded(ConversionRoundingMode.ToEven)).ShouldBe(0m);
    }

    [Theory]
    [InlineData("12345.678", 4, "12350")]
    [InlineData("0.0123456", 3, "0.0123")]
    [InlineData("-987.65", 3, "-988")]
    public void Significant_digit_rounding_handles_magnitude_and_sign(string input, int digits, string expected)
    {
        var precision = new ConversionPrecision(
            ConversionPrecisionKind.Stated,
            significantDigits: digits,
            roundingRequirement: ConversionRoundingRequirement.AtEvaluationBoundary);
        var environment = Environment(Descriptor("significant", Unit.A, Unit.B, ExactRational.One, ConversionExactness.Approximate, precision));

        environment.Convert(
            decimal.Parse(input, System.Globalization.CultureInfo.InvariantCulture),
            Unit.A,
            Unit.B,
            Rounded(ConversionRoundingMode.ToEven)).ShouldBe(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Unknown_precision_never_becomes_exact_through_cache_precompute_or_serialization()
    {
        var descriptor = Descriptor("unknown", Unit.A, Unit.B, Rational(2), ConversionExactness.Approximate, ConversionPrecision.Unknown);
        var environment = Environment(descriptor);
        var options = Options();
        var profile = new ConversionProfile<Unit>("profile", [new ConversionPair<Unit>(Unit.A, Unit.B)]);

        environment.Precompute(profile, options);
        environment.Resolve(Unit.A, Unit.B, options).Precision.Kind.ShouldBe(ConversionPrecisionKind.Unknown);
        environment.Resolve(Unit.A, Unit.B, options).IsExact.ShouldBeFalse();
        environment.PlanCompilationCount.ShouldBe(1);
        environment.TryConvert(1m, Unit.A, Unit.B, Rounded(ConversionRoundingMode.ToEven)).NumericFailureKind.ShouldBe(ConversionNumericFailureKind.UnsupportedPrecision);

        var unknownSnapshot = new PrecisionSnapshot(descriptor.Exactness, descriptor.Precision);
        var unknownCopy = JsonSerializer.Deserialize<PrecisionSnapshot>(JsonSerializer.Serialize(unknownSnapshot));
        unknownCopy.ShouldNotBeNull().Exactness.ShouldBe(ConversionExactness.Approximate);
        unknownCopy.Precision.Kind.ShouldBe(ConversionPrecisionKind.Unknown);

        var statedDescriptor = Descriptor(
            "stated",
            Unit.A,
            Unit.B,
            Rational(2),
            ConversionExactness.Approximate,
            new ConversionPrecision(ConversionPrecisionKind.Stated, significantDigits: 5, absoluteUncertainty: Rational(1, 100)));
        var statedSnapshot = new PrecisionSnapshot(statedDescriptor.Exactness, statedDescriptor.Precision);
        var statedCopy = JsonSerializer.Deserialize<PrecisionSnapshot>(JsonSerializer.Serialize(statedSnapshot));
        statedCopy.ShouldNotBeNull().Exactness.ShouldBe(ConversionExactness.Approximate);
        statedCopy.Precision.ShouldBe(statedDescriptor.Precision);
    }

    [Fact]
    public void Legacy_null_options_constructor_remains_unambiguous()
    {
        var options = new ConversionOptions(null);

        options.Policy.ShouldBe(ConversionPolicy.ExactOnly);
        options.EvaluationPolicy.ShouldBe(ConversionEvaluationPolicy.Unrounded);
    }

    [Fact]
    public void Equal_ranked_paths_with_conflicting_precision_are_ambiguous()
    {
        var threeDigits = new ConversionPrecision(ConversionPrecisionKind.Stated, significantDigits: 3);
        var fiveDigits = new ConversionPrecision(ConversionPrecisionKind.Stated, significantDigits: 5);
        var environment = Environment(
            Descriptor("three-digits", Unit.A, Unit.B, Rational(2), ConversionExactness.Approximate, threeDigits),
            Descriptor("five-digits", Unit.A, Unit.B, Rational(2), ConversionExactness.Approximate, fiveDigits));

        var resolution = environment.TryResolve(Unit.A, Unit.B, Options());

        resolution.Status.ShouldBe(ConversionResolutionStatus.AmbiguousPath);
        resolution.Diagnostic.ShouldNotBeNull().ConflictingPaths.Count.ShouldBe(2);
    }

    [Fact]
    public void Overflow_and_underflow_are_distinct_numeric_failures()
    {
        var overflow = Environment(Descriptor("overflow", Unit.A, Unit.B, new ExactRational(BigInteger.Pow(10, 100), BigInteger.One)));
        var underflow = Environment(Descriptor("underflow", Unit.A, Unit.B, new ExactRational(BigInteger.One, BigInteger.Pow(10, 29))));
        var roundsUpButStillUnderflows = Environment(Descriptor("underflow-round-up", Unit.A, Unit.B, new ExactRational(6, BigInteger.Pow(10, 29))));

        overflow.TryConvert(1m, Unit.A, Unit.B).NumericFailureKind.ShouldBe(ConversionNumericFailureKind.Overflow);
        underflow.TryConvert(1m, Unit.A, Unit.B).NumericFailureKind.ShouldBe(ConversionNumericFailureKind.Underflow);
        roundsUpButStillUnderflows.TryConvert(1m, Unit.A, Unit.B).NumericFailureKind.ShouldBe(ConversionNumericFailureKind.Underflow);
        Should.Throw<ConversionNumericEvaluationException>(() => underflow.Convert(1m, Unit.A, Unit.B))
            .FailureKind.ShouldBe(ConversionNumericFailureKind.Underflow);
    }

    [Fact]
    public void Long_exact_paths_and_reverse_evaluation_keep_round_trip_tolerance_bounded()
    {
        var descriptors = new List<ConversionDescriptor<int>>();
        for (var index = 0; index < 24; index++)
        {
            descriptors.Add(new ConversionDescriptor<int>(
                $"step-{index:D2}",
                index,
                index + 1,
                new ExactAffineTransform(Rational(10, 9), ExactRational.Zero),
                ConversionExactness.Exact,
                "authority",
                $"source:{index}"));
        }

        var environment = new ConversionEnvironment<int>("long", "v1", descriptors);
        var forward = environment.Convert(123.456m, 0, 24);
        var roundTrip = environment.Convert(forward, 24, 0);

        environment.Resolve(0, 24).Precision.IsExact.ShouldBeTrue();
        Math.Abs(roundTrip - 123.456m).ShouldBeLessThanOrEqualTo(0.00000000000000000000000001m);
    }

    private static ConversionOptions Options() => new(new ConversionPolicy(allowApproximate: true));

    private static ConversionOptions Rounded(ConversionRoundingMode mode) =>
        ConversionOptions.ForEvaluation(
            new ConversionEvaluationPolicy(applyPrecisionRounding: true, mode),
            new ConversionPolicy(allowApproximate: true),
            effectiveAt: null,
            context: null);

    private static ConversionEnvironment<Unit> Environment(params ConversionDescriptor<Unit>[] descriptors) =>
        new("precision", "v1", descriptors);

    private static ConversionDescriptor<Unit> Descriptor(
        string identity,
        Unit source,
        Unit target,
        ExactRational scale,
        ConversionExactness exactness = ConversionExactness.Exact,
        ConversionPrecision? precision = null) =>
        new(
            identity,
            source,
            target,
            new ExactAffineTransform(scale, ExactRational.Zero),
            exactness,
            precision ?? (exactness == ConversionExactness.Exact ? ConversionPrecision.Exact : ConversionPrecision.Unknown),
            "authority",
            "source:" + identity);

    private static ExactRational Rational(int numerator, int denominator = 1) => new(numerator, denominator);

    private enum Unit
    {
        A,
        B,
        C,
        D,
    }

    private sealed record PrecisionSnapshot(ConversionExactness Exactness, ConversionPrecision Precision);
}
