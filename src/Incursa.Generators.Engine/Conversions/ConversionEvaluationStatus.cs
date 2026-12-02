namespace Incursa.Generators.Engine.Conversions;

public enum ConversionEvaluationStatus
{
    Success,
    NoPath,
    AmbiguousPath,
    MissingContext,
    NumericFailure,
}
