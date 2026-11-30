namespace Incursa.Generators;

using Incursa.Generators.Engine;

public sealed class RoslynSourceArtifact
{
    public RoslynSourceArtifact(string hintName, GeneratedArtifact artifact)
    {
        HintName = hintName;
        Artifact = artifact;
    }

    public string HintName { get; }

    public GeneratedArtifact Artifact { get; }
}
