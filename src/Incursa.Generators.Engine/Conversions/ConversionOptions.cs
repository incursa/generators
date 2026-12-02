namespace Incursa.Generators.Engine.Conversions;

using System.Text;

public sealed class ConversionOptions
{
    public ConversionOptions(ConversionPolicy? policy = null, DateTimeOffset? effectiveAt = null, ConversionContext? context = null)
    {
        EvaluationPolicy = ConversionEvaluationPolicy.Unrounded;
        Policy = policy ?? ConversionPolicy.ExactOnly;
        EffectiveAt = effectiveAt;
        Context = context ?? ConversionContext.Empty;
    }

    private ConversionOptions(ConversionEvaluationPolicy evaluationPolicy, ConversionPolicy? policy, DateTimeOffset? effectiveAt, ConversionContext? context)
    {
        EvaluationPolicy = evaluationPolicy;
        Policy = policy ?? ConversionPolicy.ExactOnly;
        EffectiveAt = effectiveAt;
        Context = context ?? ConversionContext.Empty;
    }

    public static ConversionOptions ForEvaluation(ConversionEvaluationPolicy evaluationPolicy, ConversionPolicy? policy = null, DateTimeOffset? effectiveAt = null, ConversionContext? context = null) =>
        new(evaluationPolicy ?? throw new ArgumentNullException(nameof(evaluationPolicy)), policy, effectiveAt, context);

    public static ConversionOptions Default { get; } = new();
    public ConversionPolicy Policy { get; }
    public DateTimeOffset? EffectiveAt { get; }
    public ConversionContext Context { get; }
    public ConversionEvaluationPolicy EvaluationPolicy { get; }

    internal string SemanticIdentity
    {
        get
        {
            var builder = new StringBuilder();
            ConversionIdentity.Append(builder, "policy", Policy.Identity);
            ConversionIdentity.Append(builder, EffectiveAt.HasValue ? "effective-value" : "effective-none", EffectiveAt?.ToUniversalTime().ToString("O", System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty);
            ConversionIdentity.Append(builder, Context.StableCacheIdentity is null ? "context-none" : "context-value", Context.StableCacheIdentity ?? string.Empty);
            return builder.ToString();
        }
    }
}
