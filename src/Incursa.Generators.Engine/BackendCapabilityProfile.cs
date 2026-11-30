namespace Incursa.Generators.Engine;

public sealed class BackendCapabilityProfile : IEquatable<BackendCapabilityProfile>
{
    private readonly string[] capabilities;

    public BackendCapabilityProfile(string backendId, string backendVersion, IEnumerable<string> capabilities)
    {
        if (string.IsNullOrWhiteSpace(backendId)) throw new ArgumentException("A backend ID is required.", nameof(backendId));
        if (string.IsNullOrWhiteSpace(backendVersion)) throw new ArgumentException("A backend version is required.", nameof(backendVersion));
        if (capabilities is null) throw new ArgumentNullException(nameof(capabilities));
        BackendId = backendId;
        BackendVersion = backendVersion;
        this.capabilities = capabilities.Distinct(StringComparer.Ordinal).OrderBy(static item => item, StringComparer.Ordinal).ToArray();
    }

    public string BackendId { get; }

    public string BackendVersion { get; }

    public IReadOnlyList<string> Capabilities => capabilities;

    public bool Supports(string capability) => Array.BinarySearch(capabilities, capability, StringComparer.Ordinal) >= 0;

    public bool Equals(BackendCapabilityProfile? other) =>
        other is not null
        && string.Equals(BackendId, other.BackendId, StringComparison.Ordinal)
        && string.Equals(BackendVersion, other.BackendVersion, StringComparison.Ordinal)
        && capabilities.SequenceEqual(other.capabilities);

    public override bool Equals(object? obj) => Equals(obj as BackendCapabilityProfile);

    public override int GetHashCode() => (BackendId, BackendVersion, string.Join("\n", capabilities)).GetHashCode();
}
