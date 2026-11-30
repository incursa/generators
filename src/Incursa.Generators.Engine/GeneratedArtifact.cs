namespace Incursa.Generators.Engine;

public sealed record GeneratedArtifact
{
    public GeneratedArtifact(string relativePath, string content, string kind = "source", string? definitionId = null)
    {
        RelativePath = ValidateRelativePath(relativePath);
        if (content is null) throw new ArgumentNullException(nameof(content));
        if (string.IsNullOrWhiteSpace(kind)) throw new ArgumentException("An artifact kind is required.", nameof(kind));
        Content = content.Replace("\r\n", "\n").Replace('\r', '\n');
        Kind = kind;
        DefinitionId = definitionId;
        ContentHash = Engine.ContentHash.Compute(Content);
    }

    public string RelativePath { get; }

    public string Content { get; }

    public string Kind { get; }

    public string ContentHash { get; }

    public string? DefinitionId { get; }

    private static string ValidateRelativePath(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) throw new ArgumentException("A relative path is required.", nameof(value));
        var normalized = value.Replace('\\', '/');
        if (Path.IsPathRooted(normalized) || normalized.Split('/').Any(static segment => segment is "" or "." or ".."))
        {
            throw new ArgumentException($"Artifact path '{value}' is not a safe relative path.", nameof(value));
        }

        return normalized;
    }
}
