namespace Incursa.Generators.Engine;

public sealed class PortableDefinitionSet : IEquatable<PortableDefinitionSet>
{
    private readonly PortableDefinitionDocument[] definitions;

    private PortableDefinitionSet(IEnumerable<PortableDefinitionDocument> definitions)
    {
        if (definitions is null) throw new ArgumentNullException(nameof(definitions));
        this.definitions = definitions.OrderBy(static item => item.Id, StringComparer.Ordinal).ToArray();
        CanonicalRepresentation = string.Join("\n", this.definitions.Select(static item => item.CanonicalSemanticJson));
    }

    public IReadOnlyList<PortableDefinitionDocument> Definitions => definitions;

    public string CanonicalRepresentation { get; }

    public static PortableDefinitionSet? CreateValidated(
        IEnumerable<PortableDefinitionDocument> definitions,
        ICollection<GenerationDiagnostic> diagnostics)
    {
        if (definitions is null) throw new ArgumentNullException(nameof(definitions));
        if (diagnostics is null) throw new ArgumentNullException(nameof(diagnostics));
        var materialized = definitions.ToArray();
        foreach (var group in materialized.GroupBy(static item => item.Id, StringComparer.Ordinal).Where(static item => item.Count() > 1))
        {
            var ordered = group.OrderBy(static item => item.Source.Path, StringComparer.Ordinal).ToArray();
            diagnostics.Add(new GenerationDiagnostic(
                "GENV2108",
                GenerationDiagnosticSeverity.Error,
                $"Definition ID '{group.Key}' is declared by multiple authoring inputs. A definition must have exactly one authoritative frontend.",
                ordered[0].Locations.Find("/id"),
                ordered.Skip(1).Select(static item => item.Locations.Find("/id")).ToArray()));
        }

        return diagnostics.Any(static item => item.Severity == GenerationDiagnosticSeverity.Error)
            ? null
            : new PortableDefinitionSet(materialized);
    }

    public bool Equals(PortableDefinitionSet? other) => other is not null && definitions.SequenceEqual(other.definitions);

    public override bool Equals(object? obj) => Equals(obj as PortableDefinitionSet);

    public override int GetHashCode()
    {
        var hash = 17;
        foreach (var definition in definitions) hash = (hash * 31) + definition.GetHashCode();
        return hash;
    }
}
