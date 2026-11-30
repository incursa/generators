namespace Incursa.Generators.Engine;

public enum GenerationDiagnosticSeverity
{
    Info,
    Warning,
    Error,
}

public sealed record GenerationDiagnostic(
    string Id,
    GenerationDiagnosticSeverity Severity,
    string Message,
    SourceLocation? Location = null,
    IReadOnlyList<SourceLocation>? RelatedLocations = null);
