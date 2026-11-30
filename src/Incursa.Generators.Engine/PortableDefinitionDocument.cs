namespace Incursa.Generators.Engine;

public sealed record PortableDefinitionDocument(
    string Id,
    PortableDefinitionFamily Family,
    string SchemaVersion,
    string CanonicalSemanticJson,
    ResolvedCapabilityProfile Capabilities,
    AuthoringFrontendKind Frontend,
    SourceLocation Source,
    SourceMap Locations)
{
    public static PortableDefinitionDocument Create(
        string id,
        PortableDefinitionFamily family,
        string schemaVersion,
        string canonicalSemanticJson,
        ResolvedCapabilityProfile capabilities,
        AuthoringFrontendKind frontend,
        SourceLocation source,
        SourceMap? locations = null)
    {
        if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("A portable definition ID is required.", nameof(id));
        if (string.IsNullOrWhiteSpace(schemaVersion)) throw new ArgumentException("A schema version is required.", nameof(schemaVersion));
        if (string.IsNullOrWhiteSpace(canonicalSemanticJson)) throw new ArgumentException("Canonical semantic JSON is required.", nameof(canonicalSemanticJson));
        if (capabilities is null) throw new ArgumentNullException(nameof(capabilities));
        if (source is null) throw new ArgumentNullException(nameof(source));
        return new PortableDefinitionDocument(id, family, schemaVersion, canonicalSemanticJson, capabilities, frontend, source, locations ?? SourceMap.Root(source));
    }
}
