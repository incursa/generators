namespace Incursa.Generators.Engine;

public sealed class SourceMap : IEquatable<SourceMap>
{
    private readonly SourceLocation[] locations;

    private SourceMap(IEnumerable<SourceLocation> locations)
    {
        this.locations = locations
            .GroupBy(static item => item.Pointer, StringComparer.Ordinal)
            .Select(static group => group.First())
            .OrderBy(static item => item.Pointer, StringComparer.Ordinal)
            .ToArray();
    }

    public IReadOnlyList<SourceLocation> Locations => locations;

    public static SourceMap Root(SourceLocation source)
    {
        if (source is null) throw new ArgumentNullException(nameof(source));
        return new SourceMap(new[] { source with { Pointer = string.Empty } });
    }

    internal static SourceMap Create(IEnumerable<SourceLocation> locations) => new(locations);

    public SourceLocation Find(string pointer)
    {
        pointer ??= string.Empty;
        var candidate = pointer;
        while (true)
        {
            var location = locations.FirstOrDefault(item => string.Equals(item.Pointer, candidate, StringComparison.Ordinal));
            if (location is not null) return location with { Pointer = pointer };
            var separator = candidate.LastIndexOf('/');
            if (separator < 0) break;
            candidate = candidate.Substring(0, separator);
        }

        return locations[0] with { Pointer = pointer };
    }

    public bool Equals(SourceMap? other) => other is not null && locations.SequenceEqual(other.locations);

    public override bool Equals(object? obj) => Equals(obj as SourceMap);

    public override int GetHashCode()
    {
        var hash = 17;
        foreach (var location in locations) hash = (hash * 31) + location.GetHashCode();
        return hash;
    }
}
