namespace Incursa.Generators.Engine.Conversions;

public sealed class ConversionDiagnostic<TUnit>
    where TUnit : notnull
{
    internal ConversionDiagnostic(ConversionResolutionStatus status, string graphIdentity, TUnit source, TUnit target, string policyIdentity, IEnumerable<string>? missingContextKeys = null, IEnumerable<string>? conflictingPaths = null)
    {
        Status = status;
        GraphIdentity = graphIdentity;
        Source = source;
        Target = target;
        PolicyIdentity = policyIdentity;
        MissingContextKeys = Array.AsReadOnly((missingContextKeys ?? Array.Empty<string>()).Distinct(StringComparer.Ordinal).OrderBy(static item => item, StringComparer.Ordinal).ToArray());
        ConflictingPaths = Array.AsReadOnly((conflictingPaths ?? Array.Empty<string>()).Distinct(StringComparer.Ordinal).OrderBy(static item => item, StringComparer.Ordinal).ToArray());
    }

    public ConversionResolutionStatus Status { get; }
    public string GraphIdentity { get; }
    public TUnit Source { get; }
    public TUnit Target { get; }
    public string PolicyIdentity { get; }
    public IReadOnlyList<string> MissingContextKeys { get; }
    public IReadOnlyList<string> ConflictingPaths { get; }
}
