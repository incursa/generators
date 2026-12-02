namespace Incursa.Generators.Engine.Conversions;

// This typed diagnostic intentionally does not implement legacy formatter serialization.
#pragma warning disable RCS1194
public sealed class ConversionNumericEvaluationException : ConversionException
{
    public ConversionNumericEvaluationException() { }
    public ConversionNumericEvaluationException(string message) : base(message) { }
    public ConversionNumericEvaluationException(string message, Exception innerException) : base(message, innerException) { }

    internal ConversionNumericEvaluationException(string graphIdentity, object source, object target, string policyIdentity, Exception innerException)
        : base($"The resolved conversion plan in graph '{graphIdentity}' from '{source}' to '{target}' could not be evaluated with the requested numeric representation.", graphIdentity, source, target, policyIdentity, innerException) { }
}
#pragma warning restore RCS1194
