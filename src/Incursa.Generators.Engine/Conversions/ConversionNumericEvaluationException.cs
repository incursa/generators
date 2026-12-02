namespace Incursa.Generators.Engine.Conversions;

// This typed diagnostic intentionally does not implement legacy formatter serialization.
#pragma warning disable RCS1194
public sealed class ConversionNumericEvaluationException : ConversionException
{
    public ConversionNumericEvaluationException() { FailureKind = ConversionNumericFailureKind.Arithmetic; }
    public ConversionNumericEvaluationException(string message) : base(message) { FailureKind = ConversionNumericFailureKind.Arithmetic; }
    public ConversionNumericEvaluationException(string message, Exception innerException) : base(message, innerException) { FailureKind = ConversionNumericFailureKind.Arithmetic; }

    internal ConversionNumericEvaluationException(string graphIdentity, object source, object target, string policyIdentity, ConversionNumericFailureKind failureKind, Exception innerException)
        : base($"The resolved conversion plan in graph '{graphIdentity}' from '{source}' to '{target}' failed numeric evaluation ({failureKind}).", graphIdentity, source, target, policyIdentity, innerException)
    {
        FailureKind = failureKind;
    }

    public ConversionNumericFailureKind FailureKind { get; }
}
#pragma warning restore RCS1194
