# Generator v2 authoring frontends

JSON is the canonical, portable authoring and interchange format for Generator v2. Canonical inputs use the versioned family schemas and the explicit suffixes `.catalog.json`, `.atomic.json`, and `.composite.json`. Definitions are local, pinned build inputs; parsing never downloads schemas, contexts, imports, or catalogs.

`PortableJsonDefinitionFrontend` performs strict JSON parsing, duplicate-key rejection, portable envelope validation, target-language-key rejection, deterministic property ordering, capability-profile resolution, conflict detection, and UTF-8 token source mapping. It removes the non-semantic root `$schema` annotation when producing canonical semantic JSON, preserves array order and numeric token text, and returns immutable `PortableDefinitionDocument` values. Source paths, JSON pointers, lines, and columns remain attached through semantic validation and backend negotiation.

YAML is not supported in v2. It may be reconsidered only with deterministic scalar rules, duplicate-key rejection, equivalent source mapping, bounded secure parsing, a maintained schema/tooling story, and byte-stable normalization to the canonical JSON semantics. YAML is never a persistence or interchange identity.

Partial C# declarations are an optional future convenience frontend for small project-local definitions. They may not embed large catalogs, arbitrary expressions, namespaces, CLR type encodings, or authoritative target names. A C# frontend must construct the same `PortableDefinitionDocument`, resolved `ResolvedCapabilityProfile`, and canonical semantic JSON as JSON input before semantic validation. The shared conflict rule permits exactly one authoritative frontend per portable definition ID; mixing JSON and C# declarations for one ID fails instead of merging implicitly.

Backend profiles own namespaces, target-language names, numeric representations, and integrations. ReferenceData and other producers own domain facts and may export pinned canonical JSON, but they do not own Generator schemas or parsing behavior. Generators does not fetch or copy those catalogs.
