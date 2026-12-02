namespace Incursa.Generators.Engine.Conversions;

using System.Collections.ObjectModel;

public sealed class ConversionContext
{
    private static readonly IReadOnlyDictionary<string, object?> EmptyValues =
        new ReadOnlyDictionary<string, object?>(new Dictionary<string, object?>(StringComparer.Ordinal));

    public ConversionContext(IReadOnlyDictionary<string, object?>? values = null, string? stableCacheIdentity = null)
    {
        if (values is null || values.Count == 0)
        {
            Values = EmptyValues;
        }
        else
        {
            var copy = new Dictionary<string, object?>(StringComparer.Ordinal);
            foreach (var pair in values)
            {
                if (string.IsNullOrWhiteSpace(pair.Key)) throw new ArgumentException("Context keys cannot be empty.", nameof(values));
                copy.Add(pair.Key, pair.Value);
            }

            Values = new ReadOnlyDictionary<string, object?>(copy);
        }

        StableCacheIdentity = string.IsNullOrWhiteSpace(stableCacheIdentity) ? null : stableCacheIdentity;
    }

    public static ConversionContext Empty { get; } = new();

    public IReadOnlyDictionary<string, object?> Values { get; }

    public string? StableCacheIdentity { get; }

    public bool TryGetValue(string key, out object? value) => Values.TryGetValue(key, out value);
}
