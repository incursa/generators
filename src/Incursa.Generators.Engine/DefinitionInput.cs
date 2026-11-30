namespace Incursa.Generators.Engine;

public sealed record DefinitionInput
{
    public DefinitionInput(string logicalPath, string content)
    {
        if (string.IsNullOrWhiteSpace(logicalPath)) throw new ArgumentException("A logical path is required.", nameof(logicalPath));
        if (content is null) throw new ArgumentNullException(nameof(content));
        LogicalPath = logicalPath.Replace('\\', '/');
        Content = content;
        ContentHash = Engine.ContentHash.Compute(NormalizeLineEndings(content));
    }

    public string LogicalPath { get; }

    public string Content { get; }

    public string ContentHash { get; }

    private static string NormalizeLineEndings(string value) => value.Replace("\r\n", "\n").Replace('\r', '\n');
}
