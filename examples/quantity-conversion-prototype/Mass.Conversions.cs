namespace QuantityConversionPrototype;

using QuantityConversionPrototype.Conversion;

public readonly partial struct Mass : IQuantityValue<Mass, MassUnit, decimal>
{
    public static Mass From(decimal amount, MassUnit unit) => Create(amount, unit);

    public Mass To(MassUnit targetUnit) => MassConversions.Convert(this, targetUnit);

    public ConversionResult<Mass> ToDetailed(
        MassUnit targetUnit,
        ConversionOptions? options = null) =>
        MassConversions.ConvertDetailed(this, targetUnit, options);
}

public static class MassConversions
{
    private static readonly ConversionEnvironment<Mass, MassUnit> Default =
        ConversionEnvironment<Mass, MassUnit>.Create(MassConversionData.Descriptors);

    public static int CachedPlanCount => Default.CachedPlanCount;

    public static Mass Convert(
        Mass source,
        MassUnit targetUnit,
        ConversionOptions? options = null) =>
        Default.Convert(source, targetUnit, options);

    public static decimal Convert(
        decimal amount,
        MassUnit sourceUnit,
        MassUnit targetUnit,
        ConversionOptions? options = null) =>
        Default.Convert(Mass.From(amount, sourceUnit), targetUnit, options).Amount;

    public static ConversionResult<Mass> ConvertDetailed(
        Mass source,
        MassUnit targetUnit,
        ConversionOptions? options = null) =>
        Default.ConvertDetailed(source, targetUnit, options);

    public static ConversionPlan<MassUnit> ResolvePlan(
        MassUnit sourceUnit,
        MassUnit targetUnit,
        ConversionOptions? options = null) =>
        Default.ResolvePlan(sourceUnit, targetUnit, options);

    public static void Precompute(
        ConversionProfile<MassUnit> profile,
        ConversionOptions? options = null) =>
        Default.Precompute(profile, options);

    public static ConversionEnvironment<Mass, MassUnit> CreateEnvironment(
        IEnumerable<ConversionDescriptor<MassUnit>> extensions)
    {
        ArgumentNullException.ThrowIfNull(extensions);
        return ConversionEnvironment<Mass, MassUnit>.Create(
            MassConversionData.Descriptors.Concat(extensions).ToArray());
    }

    public static class Profiles
    {
        public static ConversionProfile<MassUnit> UnitedStates { get; } = new(
            "United States customary and SI mass",
            [
                new(MassUnit.Pound, MassUnit.Kilogram),
                new(MassUnit.Ounce, MassUnit.Kilogram),
                new(MassUnit.Kilogram, MassUnit.Ounce)
            ]);
    }
}

// This file represents the desired generated descriptor projection. The JSON
// definition format for these catalog-member edges is intentionally not part of
// the prototype; the API is being tested before the portable contract is fixed.
internal static class MassConversionData
{
    internal static IReadOnlyList<ConversionDescriptor<MassUnit>> Descriptors { get; } =
    [
        new(
            "urn:conversion:pound-to-kilogram",
            MassUnit.Pound,
            MassUnit.Kilogram,
            new AffineTransform(new Rational(45_359_237, 100_000_000), Rational.Zero),
            true,
            true,
            true,
            0,
            null,
            null,
            "NIST Handbook 44 Appendix C"),
        new(
            "urn:conversion:ounce-to-pound",
            MassUnit.Ounce,
            MassUnit.Pound,
            new AffineTransform(new Rational(1, 16), Rational.Zero),
            true,
            true,
            true,
            0,
            null,
            null,
            "NIST Handbook 44 Appendix C"),
        new(
            "urn:conversion:stone-to-pound",
            MassUnit.Stone,
            MassUnit.Pound,
            new AffineTransform(new Rational(14, 1), Rational.Zero),
            true,
            true,
            true,
            0,
            null,
            null,
            "NIST Handbook 44 Appendix C")
    ];
}
