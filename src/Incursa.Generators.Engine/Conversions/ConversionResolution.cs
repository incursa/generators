namespace Incursa.Generators.Engine.Conversions;

public sealed class ConversionResolution<TUnit>
    where TUnit : notnull
{
    internal ConversionResolution(ConversionResolutionStatus status, ConversionPlan<TUnit>? plan, ConversionDiagnostic<TUnit>? diagnostic)
    {
        Status = status;
        Plan = plan;
        Diagnostic = diagnostic;
    }

    public ConversionResolutionStatus Status { get; }
    public bool Success => Status == ConversionResolutionStatus.Success;
    public ConversionPlan<TUnit>? Plan { get; }
    public ConversionDiagnostic<TUnit>? Diagnostic { get; }
}
