namespace Incursa.Generators;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Incursa.Generators.Engine;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

public sealed class RoslynIncrementalGenerationAdapter<T> : IIncrementalGenerator
{
    private readonly DeterministicGenerationEngine<T> engine;
    private readonly string[] candidateSuffixes;
    private readonly string[] requiredCapabilities;

    public RoslynIncrementalGenerationAdapter(
        DeterministicGenerationEngine<T> engine,
        IEnumerable<string> candidateSuffixes,
        IEnumerable<string>? requiredCapabilities = null)
    {
        this.engine = engine ?? throw new ArgumentNullException(nameof(engine));
        if (candidateSuffixes is null) throw new ArgumentNullException(nameof(candidateSuffixes));
        this.candidateSuffixes = candidateSuffixes.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(static item => item, StringComparer.OrdinalIgnoreCase).ToArray();
        if (this.candidateSuffixes.Length == 0 || this.candidateSuffixes.Any(string.IsNullOrWhiteSpace))
        {
            throw new ArgumentException("At least one non-empty candidate suffix is required.", nameof(candidateSuffixes));
        }

        this.requiredCapabilities = (requiredCapabilities ?? Array.Empty<string>()).Distinct(StringComparer.Ordinal).OrderBy(static item => item, StringComparer.Ordinal).ToArray();
    }

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var projectDirectory = context.AnalyzerConfigOptionsProvider.Select(static (options, _) =>
            options.GlobalOptions.TryGetValue("build_property.ProjectDir", out var value) ? value : null);
        var inputs = context.AdditionalTextsProvider
            .Where(IsCandidate)
            .Combine(projectDirectory)
            .Select(static (pair, cancellationToken) => new DefinitionInput(
                CreateLogicalPath(pair.Left.Path, pair.Right),
                pair.Left.GetText(cancellationToken)?.ToString() ?? string.Empty))
            .Collect()
            .Select(static (definitions, _) => new DefinitionBatch(definitions))
            .WithComparer(EqualityComparer<DefinitionBatch>.Default);

        context.RegisterSourceOutput(inputs, (productionContext, definitions) =>
        {
            var result = engine.Generate(
                new GenerationRequest(definitions, requiredCapabilities),
                productionContext.CancellationToken);
            foreach (var diagnostic in result.Diagnostics)
            {
                productionContext.ReportDiagnostic(ToRoslynDiagnostic(diagnostic));
            }

            if (result.Success) RoslynArtifactDelivery.AddSources(productionContext, result);
        });
    }

    private bool IsCandidate(AdditionalText text) =>
        candidateSuffixes.Any(suffix => text.Path.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));

    private static string CreateLogicalPath(string path, string? projectDirectory)
    {
        if (string.IsNullOrWhiteSpace(projectDirectory) || !Path.IsPathRooted(path)) return path.Replace('\\', '/');
        var root = Path.GetFullPath(projectDirectory);
        var absolutePath = Path.GetFullPath(path);
        var prefix = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return absolutePath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            ? absolutePath.Substring(prefix.Length).Replace('\\', '/')
            : path.Replace('\\', '/');
    }

    private static Diagnostic ToRoslynDiagnostic(GenerationDiagnostic diagnostic)
    {
        var severity = diagnostic.Severity switch
        {
            GenerationDiagnosticSeverity.Info => DiagnosticSeverity.Info,
            GenerationDiagnosticSeverity.Warning => DiagnosticSeverity.Warning,
            _ => DiagnosticSeverity.Error,
        };
        var descriptor = new DiagnosticDescriptor(
            diagnostic.Id,
            "Generator v2 pipeline",
            "{0}",
            "Incursa.Generators.V2",
            severity,
            isEnabledByDefault: true);
        var location = ToRoslynLocation(diagnostic.Location);
        var relatedLocations = diagnostic.RelatedLocations?.Select(ToRoslynLocation).Where(static item => item != Location.None);
        return Diagnostic.Create(
            descriptor,
            location,
            relatedLocations,
            properties: null,
            messageArgs: new object?[] { diagnostic.Message });
    }

    private static Location ToRoslynLocation(SourceLocation? location)
    {
        if (location is null || string.IsNullOrWhiteSpace(location.Path)) return Location.None;
        var line = Math.Max(0, (location.Line ?? 1) - 1);
        var column = Math.Max(0, (location.Column ?? 1) - 1);
        var position = new LinePosition(line, column);
        return Location.Create(location.Path, new TextSpan(0, 0), new LinePositionSpan(position, position));
    }
}
