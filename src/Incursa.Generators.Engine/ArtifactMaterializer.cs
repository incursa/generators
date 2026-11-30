namespace Incursa.Generators.Engine;

public enum MaterializationMode
{
    Write,
    Check,
}

public sealed record MaterializationResult(bool Success, int Written, int Unchanged, int Deleted, IReadOnlyList<string> DriftedPaths);

public static class ArtifactMaterializer
{
    public static MaterializationResult Execute(string outputDirectory, GenerationResult generation, MaterializationMode mode)
    {
        if (!generation.Success) throw new InvalidOperationException("Cannot materialize an unsuccessful generation result.");
        if (string.IsNullOrWhiteSpace(outputDirectory)) throw new ArgumentException("An output directory is required.", nameof(outputDirectory));
        var root = Path.GetFullPath(outputDirectory);
        var drift = new List<string>();
        var written = 0;
        var unchanged = 0;
        var deleted = 0;

        foreach (var artifact in generation.Artifacts)
        {
            var path = ResolveContainedPath(root, artifact.RelativePath);
            if (File.Exists(path) && string.Equals(Normalize(File.ReadAllText(path)), artifact.Content, StringComparison.Ordinal))
            {
                unchanged++;
                continue;
            }

            drift.Add(artifact.RelativePath);
            if (mode == MaterializationMode.Write)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, artifact.Content);
                written++;
            }
        }

        var manifestPath = ResolveContainedPath(root, GenerationManifest.FileName);
        var prior = TryReadManifest(manifestPath);
        var current = GenerationManifest.FromResult(generation);
        var currentPaths = new HashSet<string>(current.Artifacts.Select(static item => item.Path), StringComparer.Ordinal);
        if (prior is not null)
        {
            foreach (var stale in prior.Artifacts.Where(item => !currentPaths.Contains(item.Path)).OrderBy(static item => item.Path, StringComparer.Ordinal))
            {
                var path = ResolveContainedPath(root, stale.Path);
                if (!File.Exists(path)) continue;
                drift.Add(stale.Path);
                if (mode == MaterializationMode.Write)
                {
                    File.Delete(path);
                    deleted++;
                }
            }
        }

        var manifestContent = current.Serialize();
        if (!File.Exists(manifestPath) || !string.Equals(Normalize(File.ReadAllText(manifestPath)), manifestContent, StringComparison.Ordinal))
        {
            drift.Add(GenerationManifest.FileName);
            if (mode == MaterializationMode.Write)
            {
                Directory.CreateDirectory(root);
                File.WriteAllText(manifestPath, manifestContent);
                written++;
            }
        }

        return new MaterializationResult(mode == MaterializationMode.Write || drift.Count == 0, written, unchanged, deleted, drift.Distinct(StringComparer.Ordinal).OrderBy(static item => item, StringComparer.Ordinal).ToArray());
    }

    private static GenerationManifest? TryReadManifest(string path) =>
        File.Exists(path) ? GenerationManifest.Deserialize(File.ReadAllText(path)) : null;

    private static string ResolveContainedPath(string root, string relativePath)
    {
        var path = Path.GetFullPath(Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar)));
        var prefix = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException($"Artifact path '{relativePath}' escapes the output directory.");
        return path;
    }

    private static string Normalize(string value) => value.Replace("\r\n", "\n").Replace('\r', '\n');
}
