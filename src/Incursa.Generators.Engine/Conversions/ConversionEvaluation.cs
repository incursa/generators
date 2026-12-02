namespace Incursa.Generators.Engine.Conversions;

public sealed class ConversionEvaluation<TUnit>
    where TUnit : notnull
{
    internal ConversionEvaluation(ConversionEvaluationStatus status, decimal value, ConversionPlan<TUnit>? plan, ConversionDiagnostic<TUnit>? diagnostic, Exception? numericException, ConversionNumericFailureKind? numericFailureKind = null)
    {
        Status = status;
        Value = value;
        Plan = plan;
        Diagnostic = diagnostic;
        NumericException = numericException;
        NumericFailureKind = numericFailureKind;
    }

    public ConversionEvaluationStatus Status { get; }
    public bool Success => Status == ConversionEvaluationStatus.Success;
    public decimal Value { get; }
    public ConversionPlan<TUnit>? Plan { get; }
    public ConversionDiagnostic<TUnit>? Diagnostic { get; }
    public Exception? NumericException { get; }
    public ConversionNumericFailureKind? NumericFailureKind { get; }
    public ConversionPrecisionDisposition? Precision => Plan?.Precision;
}
