namespace Incursa.Generators.Engine.Conversions;

// This typed diagnostic intentionally does not implement legacy formatter serialization.
#pragma warning disable RCS1194
public sealed class ConversionContextMissingException : ConversionException
{
    public ConversionContextMissingException() => MissingContextKeys = Array.Empty<string>();
    public ConversionContextMissingException(string message) : base(message) => MissingContextKeys = Array.Empty<string>();
    public ConversionContextMissingException(string message, Exception innerException) : base(message, innerException) => MissingContextKeys = Array.Empty<string>();

    internal ConversionContextMissingException(string graphIdentity, object source, object target, string policyIdentity, IReadOnlyList<string> missingContextKeys)
        : base($"A conversion path in graph '{graphIdentity}' from '{source}' to '{target}' requires context that was not supplied under policy '{policyIdentity}'.", graphIdentity, source, target, policyIdentity)
    {
        MissingContextKeys = missingContextKeys;
    }

    public IReadOnlyList<string> MissingContextKeys { get; }
}
#pragma warning restore RCS1194
