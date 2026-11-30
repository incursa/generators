namespace Incursa.Generators.Engine;

public sealed record SourceLocation(string Path, string Pointer = "", int? Line = null, int? Column = null)
{
    public string Path { get; } = NormalizePath(Path);

    private static string NormalizePath(string path) =>
        string.IsNullOrWhiteSpace(path) ? string.Empty : path.Replace('\\', '/');
}
