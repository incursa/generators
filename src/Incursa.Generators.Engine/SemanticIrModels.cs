namespace Incursa.Generators.Engine;

public enum SemanticPrimitiveKind
{
    String,
    Boolean,
    Int8,
    Int16,
    Int32,
    Int64,
    UInt8,
    UInt16,
    UInt32,
    UInt64,
    Guid,
    Date,
    Time,
    DateTime,
    Duration,
    Decimal,
    BigInteger,
    Rational,
}

public sealed record SemanticTypeReference(
    SemanticPrimitiveKind? Primitive,
    string? DefinitionId,
    bool Nullable = false)
{
    public bool IsGenerated => DefinitionId is not null;
}

public sealed record SemanticParsingPolicy(string Comparison, bool Trim);

public sealed record SemanticAuthorityIdentity(string Authority, string Scheme, string Value, string? Instance, SourceLocation Source)
{
    public SemanticAuthorityIdentity(string authority, string scheme, string value, string? instance)
        : this(authority, scheme, value, instance, new SourceLocation(string.Empty))
    {
    }
}

public sealed record SemanticSourceReference(string SourceId, string? RecordId, string? Edition, string? Pointer);

public sealed record SemanticMetadataField(string Name, SemanticTypeReference Type, bool Required);

public sealed record SemanticAlias(string Value, SourceLocation Source);

public sealed record SemanticCatalogMember(
    string Name,
    string Identity,
    string? Display,
    IReadOnlyList<SemanticAlias> ParseAliases,
    IReadOnlyList<SemanticAlias> SearchAliases,
    IReadOnlyList<SemanticAlias> HistoricalIdentities,
    IReadOnlyList<SemanticAuthorityIdentity> AuthorityIdentities,
    bool Deprecated,
    bool Unknown,
    string? ReplacedBy,
    IReadOnlyDictionary<string, string> Properties,
    IReadOnlyList<SemanticSourceReference> Sources,
    SourceLocation Source,
    SourceLocation IdentitySource)
{
    public SemanticCatalogMember(
        string name,
        string identity,
        string? display,
        IReadOnlyList<SemanticAlias> aliases,
        IReadOnlyList<SemanticAuthorityIdentity> authorityIdentities,
        bool deprecated,
        string? replacedBy,
        IReadOnlyDictionary<string, string> properties,
        IReadOnlyList<SemanticSourceReference> sources,
        SourceLocation source,
        SourceLocation identitySource)
        : this(name, identity, display, aliases, Array.Empty<SemanticAlias>(), Array.Empty<SemanticAlias>(), authorityIdentities, deprecated, false, replacedBy, properties, sources, source, identitySource)
    {
    }

    // Compatibility alias for the provisional v2 IR surface. New code should use ParseAliases.
    public IReadOnlyList<SemanticAlias> Aliases => ParseAliases;
}

public sealed record SemanticValidationRule(string Name, string CanonicalValue, SemanticExactNumber? ExactNumber, SourceLocation Source);

public sealed record SemanticCompositePart(string Name, SemanticTypeReference Type, bool Optional, SourceLocation Source);

public sealed record SemanticCompositeEncoding(
    string Kind,
    string Delimiter,
    string Escape,
    string? Version,
    int? MaximumLength,
    string Ordering,
    string Normalization,
    string JsonRepresentation)
{
    public SemanticCompositeEncoding(string kind, string delimiter, string escape, string? version, int? maximumLength)
        : this(kind, delimiter, escape, version, maximumLength, "definition", "none", "scalar")
    {
    }
}

public enum SemanticExactNumberKind
{
    Integer,
    Decimal,
    Rational,
    Approximate,
}

public sealed record SemanticExactNumber(
    SemanticExactNumberKind Kind,
    string? Value = null,
    string? Coefficient = null,
    int? Scale = null,
    string? Numerator = null,
    string? Denominator = null,
    int? Precision = null,
    string? AbsoluteError = null,
    string? RelativeError = null);

public sealed record SemanticNumericInterval(
    SemanticExactNumber? Minimum,
    SemanticExactNumber? Maximum,
    bool MinimumInclusive,
    bool MaximumInclusive,
    SourceLocation Source);

public sealed record SemanticDimensionExponent(string Numerator, string Denominator);

public sealed record SemanticQuantityContract(
    string Kind,
    IReadOnlyDictionary<string, SemanticDimensionExponent> Dimension,
    IReadOnlyList<string> CompatibleKinds,
    SourceLocation Source);

public enum SemanticTransformKind
{
    Fixed,
    Affine,
    External,
}

public sealed record SemanticTransform(
    string Name,
    string TargetDefinitionId,
    SemanticTransformKind Kind,
    SemanticExactNumber? Scale,
    SemanticExactNumber? Offset,
    string? Capability,
    string Direction,
    string Exactness,
    string Overflow,
    string Rounding,
    bool ContextRequired,
    string Inverse,
    string Composition,
    SemanticNumericInterval? Domain,
    SemanticNumericInterval? Range,
    SourceLocation Source);

public sealed class SemanticIrDefinition : IEquatable<SemanticIrDefinition>
{
    internal SemanticIrDefinition(
        string id,
        PortableDefinitionFamily family,
        string defaultBehavior,
        string? explicitDefaultValue,
        string openness,
        SemanticParsingPolicy parsing,
        SemanticTypeReference? storage,
        IEnumerable<string> normalization,
        IEnumerable<SemanticValidationRule> validation,
        IEnumerable<SemanticMetadataField> metadata,
        IEnumerable<SemanticCatalogMember> members,
        IEnumerable<SemanticCompositePart> parts,
        SemanticCompositeEncoding? encoding,
        SemanticQuantityContract? quantity,
        IEnumerable<SemanticTransform> transforms,
        IEnumerable<SemanticSourceReference> sources,
        ResolvedCapabilityProfile capabilities,
        SourceMap locations,
        string canonicalRepresentation)
    {
        Id = id;
        Family = family;
        DefaultBehavior = defaultBehavior;
        ExplicitDefaultValue = explicitDefaultValue;
        Openness = openness;
        Parsing = parsing;
        Storage = storage;
        Normalization = normalization.ToArray();
        Validation = validation.OrderBy(static item => item.Name, StringComparer.Ordinal).ToArray();
        Metadata = metadata.OrderBy(static item => item.Name, StringComparer.Ordinal).ToArray();
        Members = members.OrderBy(static item => item.Name, StringComparer.Ordinal).ToArray();
        Parts = parts.ToArray();
        Encoding = encoding;
        Quantity = quantity;
        Transforms = transforms.OrderBy(static item => item.Name, StringComparer.Ordinal).ToArray();
        Sources = sources.OrderBy(static item => item.SourceId, StringComparer.Ordinal).ThenBy(static item => item.RecordId, StringComparer.Ordinal).ToArray();
        Capabilities = capabilities;
        Locations = locations;
        CanonicalRepresentation = canonicalRepresentation;
    }

    public string Id { get; }

    public PortableDefinitionFamily Family { get; }

    public string DefaultBehavior { get; }

    public string? ExplicitDefaultValue { get; }

    public string Openness { get; }

    public SemanticParsingPolicy Parsing { get; }

    public SemanticTypeReference? Storage { get; }

    public IReadOnlyList<string> Normalization { get; }

    public IReadOnlyList<SemanticValidationRule> Validation { get; }

    public IReadOnlyList<SemanticMetadataField> Metadata { get; }

    public IReadOnlyList<SemanticCatalogMember> Members { get; }

    public IReadOnlyList<SemanticCompositePart> Parts { get; }

    public SemanticCompositeEncoding? Encoding { get; }

    public SemanticQuantityContract? Quantity { get; }

    public IReadOnlyList<SemanticTransform> Transforms { get; }

    public IReadOnlyList<SemanticSourceReference> Sources { get; }

    public ResolvedCapabilityProfile Capabilities { get; }

    public SourceMap Locations { get; }

    public string CanonicalRepresentation { get; }

    public bool Equals(SemanticIrDefinition? other) =>
        other is not null
        && string.Equals(CanonicalRepresentation, other.CanonicalRepresentation, StringComparison.Ordinal)
        && Locations.Equals(other.Locations);

    public override bool Equals(object? obj) => Equals(obj as SemanticIrDefinition);

    public override int GetHashCode() => (CanonicalRepresentation, Locations).GetHashCode();
}

public sealed class SemanticIrModel : IEquatable<SemanticIrModel>
{
    public const string CurrentVersion = "2.0";

    private readonly SemanticIrDefinition[] definitions;

    public SemanticIrModel(IEnumerable<SemanticIrDefinition> definitions)
    {
        if (definitions is null) throw new ArgumentNullException(nameof(definitions));
        this.definitions = definitions.OrderBy(static item => item.Id, StringComparer.Ordinal).ToArray();
        CanonicalRepresentation = string.Join("\n", this.definitions.Select(static item => item.CanonicalRepresentation));
    }

    public string Version => CurrentVersion;

    public IReadOnlyList<SemanticIrDefinition> Definitions => definitions;

    public string CanonicalRepresentation { get; }

    public bool Equals(SemanticIrModel? other) => other is not null && definitions.SequenceEqual(other.definitions);

    public override bool Equals(object? obj) => Equals(obj as SemanticIrModel);

    public override int GetHashCode()
    {
        var hash = 17;
        foreach (var definition in definitions) hash = (hash * 31) + definition.GetHashCode();
        return hash;
    }
}
