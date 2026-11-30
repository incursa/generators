namespace Incursa.Generators.Engine;

using System.Text.Json;

public sealed record GenerationManifest(
    int Version,
    string EngineVersion,
    string SchemaVersion,
    string IrVersion,
    string BackendId,
    string BackendVersion,
    string InputHash,
    string? SemanticHash,
    string? OutputHash,
    IReadOnlyList<string> SelectedScope,
    IReadOnlyList<GenerationManifestInput> Inputs,
    IReadOnlyList<GenerationManifestDefinition> Definitions,
    IReadOnlyList<GenerationManifestArtifact> Artifacts)
{
    private static readonly JsonSerializerOptions SerializerOptions = new() { WriteIndented = true };

    public const string FileName = ".incursa-generation.manifest.json";

    public static GenerationManifest FromResult(GenerationResult result) =>
        new(
            2,
            result.EngineVersion,
            result.SchemaVersion ?? "unknown",
            result.SemanticVersion ?? SemanticIrModel.CurrentVersion,
            result.BackendId,
            result.BackendVersion,
            result.InputHash,
            result.SemanticHash,
            result.Artifacts.Count == 0 ? null : ContentHash.Compute(string.Join("\n", result.Artifacts.Select(static item => $"{item.RelativePath}\n{item.ContentHash}"))),
            result.SelectedScope.OrderBy(static item => item, StringComparer.Ordinal).ToArray(),
            result.Inputs.OrderBy(static item => item.LogicalPath, StringComparer.Ordinal).Select(static item => new GenerationManifestInput(item.LogicalPath, item.ContentHash)).ToArray(),
            result.Definitions.OrderBy(static item => item.Id, StringComparer.Ordinal).Select(static item => new GenerationManifestDefinition(item.Id, item.Family, item.SourcePath, item.Profile, item.ProfileVersion, item.SemanticHash)).ToArray(),
            result.Artifacts.OrderBy(static item => item.RelativePath, StringComparer.Ordinal).Select(static item => new GenerationManifestArtifact(item.RelativePath, item.Kind, item.ContentHash, item.DefinitionId)).ToArray());

    public string Serialize() => JsonSerializer.Serialize(this, SerializerOptions).Replace("\r\n", "\n") + "\n";

    public static GenerationManifest Deserialize(string content) =>
        JsonSerializer.Deserialize<GenerationManifest>(content) ?? throw new InvalidDataException("Generation manifest is empty.");
}

public sealed record GenerationManifestInput(string Path, string ContentHash);

public sealed record GenerationManifestDefinition(
    string Id,
    string Family,
    string SourcePath,
    string Profile,
    string ProfileVersion,
    string SemanticHash);

public sealed record GenerationManifestArtifact(string Path, string Kind, string ContentHash, string? DefinitionId);
