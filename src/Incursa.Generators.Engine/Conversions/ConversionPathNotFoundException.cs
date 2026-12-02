namespace Incursa.Generators.Engine.Conversions;

// This typed diagnostic intentionally does not implement legacy formatter serialization.
#pragma warning disable RCS1194
public sealed class ConversionPathNotFoundException : ConversionException
{
    public ConversionPathNotFoundException() { }
    public ConversionPathNotFoundException(string message) : base(message) { }
    public ConversionPathNotFoundException(string message, Exception innerException) : base(message, innerException) { }

    internal ConversionPathNotFoundException(string graphIdentity, object source, object target, string policyIdentity)
        : base($"No permitted conversion path exists in graph '{graphIdentity}' from '{source}' to '{target}' under policy '{policyIdentity}'.", graphIdentity, source, target, policyIdentity) { }
}
#pragma warning restore RCS1194
