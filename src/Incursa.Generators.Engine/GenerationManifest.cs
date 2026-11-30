namespace Incursa.Generators.Engine;

using System.Text.Json;

public sealed record GenerationManifest(
    int Version,
    string EngineVersion,
    string BackendId,
    string BackendVersion,
    string InputHash,
    string? SemanticHash,
    string? OutputHash,
    IReadOnlyList<GenerationManifestArtifact> Artifacts)
{
    private static readonly JsonSerializerOptions SerializerOptions = new() { WriteIndented = true };

    public const string FileName = ".incursa-generation.manifest.json";

    public static GenerationManifest FromResult(GenerationResult result) =>
        new(
            1,
            result.EngineVersion,
            result.BackendId,
            result.BackendVersion,
            result.InputHash,
            result.SemanticHash,
            result.OutputHash,
            result.Artifacts.Select(static item => new GenerationManifestArtifact(item.RelativePath, item.Kind, item.ContentHash)).ToArray());

    public string Serialize() => JsonSerializer.Serialize(this, SerializerOptions).Replace("\r\n", "\n") + "\n";

    public static GenerationManifest Deserialize(string content) =>
        JsonSerializer.Deserialize<GenerationManifest>(content) ?? throw new InvalidDataException("Generation manifest is empty.");
}

public sealed record GenerationManifestArtifact(string Path, string Kind, string ContentHash);
