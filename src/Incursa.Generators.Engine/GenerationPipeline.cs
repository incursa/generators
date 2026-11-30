namespace Incursa.Generators.Engine;

public sealed record SemanticDocument<T>(T Value, string Version, string CanonicalRepresentation)
{
    public string? SchemaVersion { get; init; }
}

public interface IDefinitionFrontend<T>
{
    SemanticDocument<T>? ParseAndValidate(DefinitionBatch definitions, ICollection<GenerationDiagnostic> diagnostics, CancellationToken cancellationToken);
}

public interface IGenerationBackend<T>
{
    BackendCapabilityProfile Capabilities { get; }

    IReadOnlyList<GeneratedArtifact> LowerAndEmit(SemanticDocument<T> document, ICollection<GenerationDiagnostic> diagnostics, CancellationToken cancellationToken);
}

public sealed record GenerationRequest(
    DefinitionBatch Definitions,
    IReadOnlyList<string>? RequiredCapabilities = null,
    IReadOnlyList<string>? IncludedLogicalPaths = null);

public sealed record GenerationResult(
    string EngineVersion,
    string BackendId,
    string BackendVersion,
    string InputHash,
    string? SemanticHash,
    string? OutputHash,
    IReadOnlyList<GeneratedArtifact> Artifacts,
    IReadOnlyList<GenerationDiagnostic> Diagnostics)
{
    public bool Success => Diagnostics.All(static item => item.Severity != GenerationDiagnosticSeverity.Error);

    public string? SemanticVersion { get; init; }

    public string? SchemaVersion { get; init; }

    public IReadOnlyList<GenerationInputProvenance> Inputs { get; init; } = Array.Empty<GenerationInputProvenance>();

    public IReadOnlyList<string> SelectedScope { get; init; } = Array.Empty<string>();

    public IReadOnlyList<GenerationDefinitionProvenance> Definitions { get; init; } = Array.Empty<GenerationDefinitionProvenance>();
}

public sealed record GenerationInputProvenance(string LogicalPath, string ContentHash);

public sealed record GenerationDefinitionProvenance(
    string Id,
    string Family,
    string SourcePath,
    string Profile,
    string ProfileVersion,
    string SemanticHash);

public sealed class DeterministicGenerationEngine<T>
{
    public const string CurrentVersion = "2.0";

    private readonly IDefinitionFrontend<T> frontend;
    private readonly IGenerationBackend<T> backend;

    public DeterministicGenerationEngine(IDefinitionFrontend<T> frontend, IGenerationBackend<T> backend)
    {
        this.frontend = frontend ?? throw new ArgumentNullException(nameof(frontend));
        this.backend = backend ?? throw new ArgumentNullException(nameof(backend));
    }

    public GenerationResult Generate(GenerationRequest request, CancellationToken cancellationToken = default)
    {
        if (request is null) throw new ArgumentNullException(nameof(request));
        cancellationToken.ThrowIfCancellationRequested();
        var diagnostics = new List<GenerationDiagnostic>();
        var definitions = SelectDefinitions(request, diagnostics);
        foreach (var capability in (request.RequiredCapabilities ?? Array.Empty<string>()).Distinct(StringComparer.Ordinal).OrderBy(static item => item, StringComparer.Ordinal))
        {
            if (!backend.Capabilities.Supports(capability))
            {
                diagnostics.Add(new GenerationDiagnostic("GENV2001", GenerationDiagnosticSeverity.Error, $"Backend '{backend.Capabilities.BackendId}' does not support required capability '{capability}'."));
            }
        }

        SemanticDocument<T>? document = null;
        IReadOnlyList<GeneratedArtifact> artifacts = Array.Empty<GeneratedArtifact>();
        if (!diagnostics.Any(static item => item.Severity == GenerationDiagnosticSeverity.Error))
        {
            document = frontend.ParseAndValidate(definitions, diagnostics, cancellationToken);
        }

        if (document is not null && !diagnostics.Any(static item => item.Severity == GenerationDiagnosticSeverity.Error))
        {
            artifacts = backend.LowerAndEmit(document, diagnostics, cancellationToken)
                .OrderBy(static item => item.RelativePath, StringComparer.Ordinal)
                .ToArray();
            var duplicate = artifacts.GroupBy(static item => item.RelativePath, StringComparer.Ordinal).FirstOrDefault(static group => group.Count() > 1);
            if (duplicate is not null)
            {
                diagnostics.Add(new GenerationDiagnostic("GENV2002", GenerationDiagnosticSeverity.Error, $"Backend emitted duplicate artifact path '{duplicate.Key}'."));
                artifacts = Array.Empty<GeneratedArtifact>();
            }
        }

        var semanticHash = document is null ? null : ContentHash.Compute(document.CanonicalRepresentation);
        var outputHash = artifacts.Count == 0 ? null : ContentHash.Compute(string.Join("\n", artifacts.Select(static item => $"{item.RelativePath}\n{item.ContentHash}")));
        return new GenerationResult(
            CurrentVersion,
            backend.Capabilities.BackendId,
            backend.Capabilities.BackendVersion,
            definitions.ContentHash,
            semanticHash,
            outputHash,
            artifacts,
            diagnostics.OrderBy(static item => item.Location?.Path, StringComparer.Ordinal).ThenBy(static item => item.Location?.Pointer, StringComparer.Ordinal).ThenBy(static item => item.Id, StringComparer.Ordinal).ToArray())
        {
            SemanticVersion = document?.Version,
            SchemaVersion = document?.SchemaVersion,
            Inputs = definitions.Inputs.Select(static item => new GenerationInputProvenance(item.LogicalPath, item.ContentHash)).ToArray(),
            SelectedScope = definitions.Inputs.Select(static item => item.LogicalPath).ToArray(),
            Definitions = CreateDefinitionProvenance(document),
        };
    }

    private static IReadOnlyList<GenerationDefinitionProvenance> CreateDefinitionProvenance(SemanticDocument<T>? document)
    {
        if (document is null || document.Value is not SemanticIrModel model) return Array.Empty<GenerationDefinitionProvenance>();
        return model.Definitions.Select(static item => new GenerationDefinitionProvenance(
            item.Id,
            item.Family.ToString().ToLowerInvariant(),
            item.Locations.Find("/id").Path,
            item.Capabilities.Name,
            item.Capabilities.Version,
            ContentHash.Compute(item.CanonicalRepresentation))).ToArray();
    }

    private static DefinitionBatch SelectDefinitions(GenerationRequest request, ICollection<GenerationDiagnostic> diagnostics)
    {
        if (request.IncludedLogicalPaths is null) return request.Definitions;
        var requested = new HashSet<string>(request.IncludedLogicalPaths.Select(static item => item.Replace('\\', '/')), StringComparer.Ordinal);
        var available = new HashSet<string>(request.Definitions.Inputs.Select(static item => item.LogicalPath), StringComparer.Ordinal);
        foreach (var missing in requested.Where(item => !available.Contains(item)).OrderBy(static item => item, StringComparer.Ordinal))
        {
            diagnostics.Add(new GenerationDiagnostic("GENV2003", GenerationDiagnosticSeverity.Error, $"Selected input '{missing}' was not discovered."));
        }

        return new DefinitionBatch(request.Definitions.Inputs.Where(item => requested.Contains(item.LogicalPath)));
    }
}
