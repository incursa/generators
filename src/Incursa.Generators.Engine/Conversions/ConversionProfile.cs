namespace Incursa.Generators.Engine.Conversions;

public sealed class ConversionProfile<TUnit>
    where TUnit : notnull
{
    public ConversionProfile(string name, IEnumerable<ConversionPair<TUnit>> pairs)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("A profile name is required.", nameof(name));
        if (pairs is null) throw new ArgumentNullException(nameof(pairs));
        Name = name;
        Pairs = Array.AsReadOnly(pairs.ToArray());
    }

    public string Name { get; }
    public IReadOnlyList<ConversionPair<TUnit>> Pairs { get; }
}
