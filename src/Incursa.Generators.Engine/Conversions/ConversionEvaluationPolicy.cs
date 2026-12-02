namespace Incursa.Generators.Engine.Conversions;

/// <summary>
/// Controls the bounded numeric evaluation boundary without changing plan selection.
/// </summary>
public sealed class ConversionEvaluationPolicy
{
    public ConversionEvaluationPolicy(bool applyPrecisionRounding = false, ConversionRoundingMode roundingMode = ConversionRoundingMode.ToEven)
    {
        ApplyPrecisionRounding = applyPrecisionRounding;
        RoundingMode = roundingMode;
    }

    public static ConversionEvaluationPolicy Unrounded { get; } = new();

    public bool ApplyPrecisionRounding { get; }

    public ConversionRoundingMode RoundingMode { get; }
}
