namespace Incursa.Generators.Engine.Conversions;

using System.Collections.ObjectModel;
using System.Text;

public sealed class ConversionPolicy
{
    private readonly IReadOnlyDictionary<string, int> authorityRanks;
    private readonly IReadOnlyCollection<string> permittedAuthorities;

    public ConversionPolicy(bool allowApproximate = false, IEnumerable<string>? permittedAuthorities = null, IReadOnlyDictionary<string, int>? authorityRanks = null, string? identity = null)
    {
        AllowApproximate = allowApproximate;
        var authorities = (permittedAuthorities ?? Array.Empty<string>()).ToArray();
        if (authorities.Any(static item => string.IsNullOrWhiteSpace(item))) throw new ArgumentException("Authority identities cannot be empty.", nameof(permittedAuthorities));
        this.permittedAuthorities = Array.AsReadOnly(authorities.Distinct(StringComparer.Ordinal).OrderBy(static item => item, StringComparer.Ordinal).ToArray());

        var ranks = new SortedDictionary<string, int>(StringComparer.Ordinal);
        if (authorityRanks is not null)
        {
            foreach (var pair in authorityRanks)
            {
                if (string.IsNullOrWhiteSpace(pair.Key) || pair.Value < 0) throw new ArgumentException("Authority ranks require a nonempty identity and a nonnegative rank.", nameof(authorityRanks));
                ranks.Add(pair.Key, pair.Value);
            }
        }

        this.authorityRanks = new ReadOnlyDictionary<string, int>(ranks);
        Identity = CreateIdentity(string.IsNullOrWhiteSpace(identity) ? "policy" : identity!);
    }

    public static ConversionPolicy ExactOnly { get; } = new();
    public bool AllowApproximate { get; }
    public string Identity { get; }
    public IReadOnlyCollection<string> PermittedAuthorities => permittedAuthorities;
    public IReadOnlyDictionary<string, int> AuthorityRanks => authorityRanks;
    internal bool Permits(string authorityIdentity) => permittedAuthorities.Count == 0 || permittedAuthorities.Contains(authorityIdentity, StringComparer.Ordinal);
    internal int Rank(string authorityIdentity, int descriptorRank) => authorityRanks.TryGetValue(authorityIdentity, out var rank) ? rank : descriptorRank;

    private string CreateIdentity(string identity)
    {
        var builder = new StringBuilder();
        ConversionIdentity.Append(builder, "identity", identity);
        ConversionIdentity.Append(builder, "approximate", AllowApproximate ? "1" : "0");
        foreach (var authority in permittedAuthorities) ConversionIdentity.Append(builder, "authority", authority);
        foreach (var rank in authorityRanks)
        {
            ConversionIdentity.Append(builder, "rank-authority", rank.Key);
            ConversionIdentity.Append(builder, "rank-value", rank.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        return builder.ToString();
    }
}
