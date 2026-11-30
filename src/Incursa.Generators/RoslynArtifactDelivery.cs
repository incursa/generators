namespace Incursa.Generators;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Incursa.Generators.Engine;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using System.Text;

public static class RoslynArtifactDelivery
{
    public static IReadOnlyList<RoslynSourceArtifact> PrepareSources(GenerationResult result)
    {
        if (result is null) throw new ArgumentNullException(nameof(result));
        if (!result.Success) throw new InvalidOperationException("Cannot deliver an unsuccessful generation result.");
        return result.Artifacts
            .Where(static artifact => string.Equals(artifact.Kind, "source", StringComparison.Ordinal))
            .OrderBy(static artifact => artifact.RelativePath, StringComparer.Ordinal)
            .Select(static artifact => new RoslynSourceArtifact(CreateHintName(artifact.RelativePath), artifact))
            .ToArray();
    }

    public static void AddSources(SourceProductionContext context, GenerationResult result)
    {
        foreach (var source in PrepareSources(result))
        {
            context.AddSource(source.HintName, SourceText.From(source.Artifact.Content, Encoding.UTF8));
        }
    }

    private static string CreateHintName(string relativePath) =>
        $"{ContentHash.Compute(relativePath).Substring(0, 16)}.{Path.GetFileName(relativePath)}";
}
