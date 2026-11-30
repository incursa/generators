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
    private readonly Func<CSharpTargetCapabilities, DeterministicGenerationEngine<T>>? targetAwareEngineFactory;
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

    public RoslynIncrementalGenerationAdapter(
        Func<CSharpTargetCapabilities, DeterministicGenerationEngine<T>> targetAwareEngineFactory,
        IEnumerable<string> candidateSuffixes,
        IEnumerable<string>? requiredCapabilities = null)
        : this(targetAwareEngineFactory?.Invoke(default) ?? throw new ArgumentNullException(nameof(targetAwareEngineFactory)), candidateSuffixes, requiredCapabilities)
    {
        this.targetAwareEngineFactory = targetAwareEngineFactory;
    }

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var projectDirectory = context.AnalyzerConfigOptionsProvider.Select(static (options, _) =>
            options.GlobalOptions.TryGetValue("build_property.ProjectDir", out var value) ? value : null);
        var inputs = context.AdditionalTextsProvider
            .Where(IsCandidate)
            .Combine(projectDirectory)
            .Select(static (pair, cancellationToken) => new RoslynDefinitionInput(
                CreateLogicalPath(pair.Left.Path, pair.Right),
                pair.Left.Path,
                pair.Left.GetText(cancellationToken) ?? SourceText.From(string.Empty)))
            .Collect()
            .Select(static (definitions, _) => new RoslynDefinitionBatch(definitions))
            .WithTrackingName("Incursa.GeneratorV2.DefinitionBatch")
            .WithComparer(EqualityComparer<RoslynDefinitionBatch>.Default);

        if (targetAwareEngineFactory is null)
        {
            context.RegisterSourceOutput(inputs, (productionContext, definitions) => Generate(productionContext, definitions, engine));
            return;
        }

        var target = context.CompilationProvider
            .Select(static (compilation, _) => CSharpConsumerCapabilities.Detect(compilation, int.MaxValue).ToFormattingCapabilities())
            .WithTrackingName("Incursa.GeneratorV2.TargetCapabilities")
            .WithComparer(EqualityComparer<CSharpTargetCapabilities>.Default);
        context.RegisterSourceOutput(inputs.Combine(target), (productionContext, pair) =>
            Generate(productionContext, pair.Left, targetAwareEngineFactory(pair.Right)));
    }

    private void Generate(SourceProductionContext productionContext, RoslynDefinitionBatch definitions, DeterministicGenerationEngine<T> selectedEngine)
    {
        var result = selectedEngine.Generate(
            new GenerationRequest(definitions.Definitions, requiredCapabilities),
            productionContext.CancellationToken);
        foreach (var diagnostic in result.Diagnostics)
        {
            productionContext.ReportDiagnostic(ToRoslynDiagnostic(diagnostic, definitions));
        }

        if (result.Success) RoslynArtifactDelivery.AddSources(productionContext, result);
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

    private static Diagnostic ToRoslynDiagnostic(GenerationDiagnostic diagnostic, RoslynDefinitionBatch definitions)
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
        var location = ToRoslynLocation(diagnostic.Location, definitions);
        var relatedLocations = diagnostic.RelatedLocations?.Select(item => ToRoslynLocation(item, definitions)).Where(static item => item != Location.None);
        return Diagnostic.Create(
            descriptor,
            location,
            relatedLocations,
            properties: null,
            messageArgs: new object?[] { diagnostic.Message });
    }

    private static Location ToRoslynLocation(SourceLocation? location, RoslynDefinitionBatch definitions)
    {
        if (location is null || string.IsNullOrWhiteSpace(location.Path)) return Location.None;
        if (definitions.TryGet(location.Path, out var document))
        {
            var start = location.SpanStart ?? GetPosition(document.Text, location.Line, location.Column);
            start = Math.Max(0, Math.Min(start, document.Text.Length));
            var length = Math.Max(0, Math.Min(location.SpanLength ?? (start < document.Text.Length ? 1 : 0), document.Text.Length - start));
            var span = new TextSpan(start, length);
            return Location.Create(document.PhysicalPath, span, document.Text.Lines.GetLinePositionSpan(span));
        }

        var line = Math.Max(0, (location.Line ?? 1) - 1);
        var column = Math.Max(0, (location.Column ?? 1) - 1);
        var position = new LinePosition(line, column);
        return Location.Create(location.Path, new TextSpan(0, 0), new LinePositionSpan(position, position));
    }

    private static int GetPosition(SourceText text, int? line, int? column)
    {
        var lineIndex = Math.Max(0, (line ?? 1) - 1);
        if (lineIndex >= text.Lines.Count) return text.Length;
        var sourceLine = text.Lines[lineIndex];
        return Math.Min(sourceLine.End, sourceLine.Start + Math.Max(0, (column ?? 1) - 1));
    }

    private sealed class RoslynDefinitionInput
    {
        public RoslynDefinitionInput(string logicalPath, string physicalPath, SourceText text)
        {
            LogicalPath = logicalPath;
            PhysicalPath = physicalPath;
            Text = text;
        }

        public string LogicalPath { get; }

        public string PhysicalPath { get; }

        public SourceText Text { get; }
    }

    private sealed class RoslynDefinitionBatch : IEquatable<RoslynDefinitionBatch>
    {
        private readonly RoslynDefinitionInput[] inputs;

        public RoslynDefinitionBatch(IEnumerable<RoslynDefinitionInput> inputs)
        {
            this.inputs = inputs.OrderBy(static item => item.LogicalPath, StringComparer.Ordinal).ToArray();
            Definitions = new DefinitionBatch(this.inputs.Select(static item => new DefinitionInput(item.LogicalPath, item.Text.ToString())));
        }

        public DefinitionBatch Definitions { get; }

        public bool TryGet(string logicalPath, out RoslynDefinitionInput input)
        {
            input = inputs.FirstOrDefault(item => string.Equals(item.LogicalPath, logicalPath, StringComparison.Ordinal))!;
            return input is not null;
        }

        public bool Equals(RoslynDefinitionBatch? other) => other is not null
            && inputs.Length == other.inputs.Length
            && inputs.Zip(other.inputs, static (left, right) => string.Equals(left.LogicalPath, right.LogicalPath, StringComparison.Ordinal)
                && string.Equals(left.PhysicalPath, right.PhysicalPath, StringComparison.Ordinal)
                && left.Text.ContentEquals(right.Text)).All(static equal => equal);

        public override bool Equals(object? obj) => Equals(obj as RoslynDefinitionBatch);

        public override int GetHashCode() => Definitions.GetHashCode();
    }
}
