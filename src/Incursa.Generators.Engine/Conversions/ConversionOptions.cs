namespace Incursa.Generators.Engine.Conversions;

using System.Text;

public sealed class ConversionOptions
{
    public ConversionOptions(ConversionPolicy? policy = null, DateTimeOffset? effectiveAt = null, ConversionContext? context = null)
    {
        Policy = policy ?? ConversionPolicy.ExactOnly;
        EffectiveAt = effectiveAt;
        Context = context ?? ConversionContext.Empty;
    }

    public static ConversionOptions Default { get; } = new();
    public ConversionPolicy Policy { get; }
    public DateTimeOffset? EffectiveAt { get; }
    public ConversionContext Context { get; }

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
