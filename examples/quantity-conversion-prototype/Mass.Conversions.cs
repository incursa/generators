namespace QuantityConversionPrototype;

public readonly partial struct Mass : IQuantityValue<Mass, MassUnit, decimal>
{
    public Mass ConvertTo(MassUnit targetUnit) =>
        MassConversions.Converter.Convert(this, targetUnit);

    public ConversionResult<Mass> ConvertToDetailed(
        MassUnit targetUnit,
        ConversionOptions? options = null) =>
        MassConversions.Converter.ConvertDetailed(this, targetUnit, options);
}

public static class MassConversions
{
    public static QuantityConverter<Mass, MassUnit> Converter { get; } =
        new(MassConversionData.Descriptors);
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
            new Rational(45_359_237, 100_000_000),
            0m,
            true,
            true,
            true,
            null,
            null,
            "NIST Handbook 44 Appendix C"),
        new(
            "urn:conversion:ounce-to-pound",
            MassUnit.Ounce,
            MassUnit.Pound,
            new Rational(1, 16),
            0m,
            true,
            true,
            true,
            null,
            null,
            "NIST Handbook 44 Appendix C"),
        new(
            "urn:conversion:stone-to-pound",
            MassUnit.Stone,
            MassUnit.Pound,
            new Rational(14, 1),
            0m,
            true,
            true,
            true,
            null,
            null,
            "NIST Handbook 44 Appendix C")
    ];
}
