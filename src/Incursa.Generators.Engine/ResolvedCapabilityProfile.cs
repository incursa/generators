namespace Incursa.Generators.Engine;

using System.Text;
using System.Text.Json;

public sealed class ResolvedCapabilityProfile : IEquatable<ResolvedCapabilityProfile>
{
    private readonly KeyValuePair<string, string>[] settings;

    internal ResolvedCapabilityProfile(
        string name,
        string version,
        PortableDefinitionFamily family,
        IEnumerable<KeyValuePair<string, string>> settings)
    {
        Name = name;
        Version = version;
        Family = family;
        this.settings = settings.OrderBy(static item => item.Key, StringComparer.Ordinal).ToArray();
    }

    public string Name { get; }

    public string Version { get; }

    public PortableDefinitionFamily Family { get; }

    public IReadOnlyDictionary<string, string> Settings =>
        new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(
            settings.ToDictionary(static item => item.Key, static item => item.Value, StringComparer.Ordinal));

    public bool IsEnabled(string capability) =>
        TryGet(capability, out var value) && string.Equals(value, "true", StringComparison.Ordinal);

    public bool TryGet(string capability, out string value)
    {
        foreach (var setting in settings)
        {
            if (string.Equals(setting.Key, capability, StringComparison.Ordinal))
            {
                value = setting.Value;
                return true;
            }
        }

        value = string.Empty;
        return false;
    }

    public IReadOnlyList<string> GetRequiredBackendCapabilities()
    {
        var required = new List<string>();
        foreach (var setting in settings)
        {
            if (string.Equals(setting.Value, "true", StringComparison.Ordinal)) required.Add($"value.{setting.Key}");
            else if (!string.Equals(setting.Value, "false", StringComparison.Ordinal)
                && !string.Equals(setting.Value, "none", StringComparison.Ordinal)
                && !string.Equals(setting.Value, "storage", StringComparison.Ordinal)
                && !string.Equals(setting.Value, "backendDefault", StringComparison.Ordinal))
            {
                required.Add($"value.{setting.Key}.{setting.Value}");
            }
        }

        return required.OrderBy(static item => item, StringComparer.Ordinal).ToArray();
    }

    public string ToCanonicalJson()
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("family", Family.ToString().ToLowerInvariant());
            writer.WriteString("name", Name);
            writer.WriteStartObject("settings");
            foreach (var setting in settings)
            {
                writer.WritePropertyName(setting.Key);
                if (string.Equals(setting.Value, "true", StringComparison.Ordinal)) writer.WriteBooleanValue(true);
                else if (string.Equals(setting.Value, "false", StringComparison.Ordinal)) writer.WriteBooleanValue(false);
                else writer.WriteStringValue(setting.Value);
            }

            writer.WriteEndObject();
            writer.WriteString("version", Version);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    public bool Equals(ResolvedCapabilityProfile? other) =>
        other is not null
        && string.Equals(Name, other.Name, StringComparison.Ordinal)
        && string.Equals(Version, other.Version, StringComparison.Ordinal)
        && Family == other.Family
        && settings.SequenceEqual(other.settings);

    public override bool Equals(object? obj) => Equals(obj as ResolvedCapabilityProfile);

    public override int GetHashCode() => (Name, Version, Family, ToCanonicalJson()).GetHashCode();
}
