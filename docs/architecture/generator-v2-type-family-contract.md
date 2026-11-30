# Generator v2 type families, backend boundary, and compatibility contract

Status: accepted architecture baseline for Generator v2. The current C# generator value profiles are implemented and documented in [`../value-semantics.md`](../value-semantics.md); portable versioned definitions continue to use the backend-neutral contracts below.

This decision defines Generator v2 as a language-neutral definition compiler. It inventories the current product surface, assigns every observed input to a migration outcome, and establishes the semantic contract that C# and future backends must implement. It does not itself remove a legacy surface or change generated code.

## Product contract

The canonical pipeline is:

```text
Definitions
  -> discovery
  -> parsing
  -> normalization
  -> semantic IR
  -> validation
  -> backend capability negotiation and lowering
  -> artifact generation
  -> delivery adapter
```

The semantic stages through validation are independent of output language and delivery mechanism. A backend consumes validated semantic IR; it does not re-parse definitions or invent semantic defaults. A delivery adapter invokes a backend and exposes its artifacts. Roslyn incremental generation and deterministic `.cs` materialization are therefore two delivery adapters over the same C# backend, not separate generators.

Canonical definitions and semantic IR must not contain CLR namespaces, reflection types, C# attributes or expressions, Roslyn symbols, arbitrary target-language templates, or language-specific persistence identities. Backend names, target types, framework integrations, module/package layout, and emitted APIs belong in backend profiles and lowering.

Canonical serialized identity is persistent. Internal catalog indexes, source ordering, generated field layout, hint names, target-language member names, and runtime registration order are not persistence contracts.

## Core type families

Generator v2 has three core generated-value families. A feature must fit one of these semantic contracts or satisfy the documented demand gate for a reusable extension or new family.

### Rich catalogs

A rich catalog is a named set of declared values with stable canonical identities and optional catalog-backed metadata.

Its language-neutral contract covers:

- closed membership, plus an explicitly selected open-value profile when a consumer needs values outside the declared catalog;
- named declared members without treating target-language member names as persistence identities;
- defined or invalid default behavior, including a declared `None` value that remains distinct from an invalid sentinel;
- canonical identities, authority-qualified external identities, display labels, parse aliases, search aliases, deprecated or historical identities, and replacement links as distinct concepts;
- statically stored per-member metadata, provenance references, and partial metadata availability rules;
- ordinal identity comparison with explicitly configured case and whitespace normalization for parsing only;
- canonical formatting and serialization that never emit an alias;
- deterministic enumeration, equality, hashing, ordering intent, parsing, matching, and serialization intent; and
- checked-in custom identities without runtime registration handles or truncated hash identities.

An open catalog profile does not make process-local registration part of identity. Undeclared values use an explicit validated open-value contract; they cannot masquerade as declared members.

### Atomic values

An atomic value has one semantic scalar storage value plus validation and normalization rules.

Its language-neutral contract covers:

- deliberately supported scalar kinds such as string, signed and unsigned integer, Boolean, GUID, decimal, date/time-like values, and exact-number kinds added through the portable numeric capability;
- explicit null, empty, zero, and invalid-default semantics;
- normalization before validation when normalization is enabled;
- throwing `Create` and `Parse` operations and nonthrowing `TryCreate` and `TryParse` operations where coherent;
- selected conversions and operators rather than automatic forwarding of the backing type's complete surface;
- equality, hashing, ordering, canonical formatting, and serialization intent; and
- representation, allocation, and size constraints expressed as backend capabilities rather than canonical syntax.

Validation and normalization are data, named rules, or bounded semantic capabilities. Arbitrary source expressions are not portable validation.

### Composite and encoded values

A composite value has multiple typed logical parts and one canonical persisted representation.

Its language-neutral contract covers:

- ordered, named parts using supported primitives or generated values;
- required and optional parts, maximum lengths, and explicit versioning;
- delimiter, escaping, bookend, and normalization rules;
- unambiguous parse and canonical format behavior;
- equality and hashing over canonical logical value;
- rejection of ambiguous or noncanonical encodings unless an explicit normalization rule maps them to one canonical identity; and
- a distinction between scalar persistence and optional structured serialization.

The existing delimiter-oriented multi-value format is a migration input to this family, not the permanent semantic model.

## Reusable semantic extensions

Some capabilities describe definitions and relationships rather than a fourth generated-value family.

- Authority-qualified identities, aliases, deprecation, history, replacement links, and provenance are reusable catalog and metadata capabilities.
- Arbitrary-precision integers, exact decimals, rationals, approximate values with precision metadata, and fixed or affine transforms are a reusable exact-number and declarative-transform extension over the semantic IR.
- Backend naming profiles, source locations, capability negotiation, manifests, hashes, and selective generation are compiler infrastructure.

Quantity kinds, dimensions, units, currencies, packaging, commercial measures, compatibility facts, conversion facts, source acquisition, authority precedence, and contextual runtime data remain consumer-owned domain facts. `incursa/reference-data` may project those facts into generic Generator definitions, but Generators does not own their catalogs or source-specific normalization.

The exact-number and transform extension does not make units a Generator family. Context-required and named nonlinear transforms may be represented as declared capabilities, but Generator v2 must not accept executable conversion strings. A backend either supports the declared capability or emits an actionable unsupported-feature diagnostic.

## Current input inventory and disposition

The package build props, incremental generators, core generators, schemas, tests, and application-definition tool were inspected at merge commit `ee27b3c2db88631570d7d35b84cfbb6759dcff0c`.

| Observed input | Current generated surface | V2 disposition |
| --- | --- | --- |
| `*.enum.json`, `*.string_enum.json` | Partial readonly record struct; named values; `AllValues`; `Value`, display name, validity and catalog metadata; `From`, `Parse`, `TryParse`; matching; equality, hashing and ordering; canonical `ToString`; JSON and type converters; optional EF value converter; partial extension hooks | Migrate to rich catalogs. Preserve canonical identities and deliberate compatibility members through a C# legacy profile. New portable definitions use the versioned catalog schema. |
| `*.number_enum.json` | Partial readonly record struct; named values; `AllValues`; per-instance `Value` and display name; `Match`/`TryMatch`; `FromValue`/`TryFromValue`; parse APIs; equality, hashing and ordering; JSON and type converters; optional EF value converter | Migrate to rich catalogs with breaking fixes for default behavior and storage. Number identity and metadata become validated IR; per-instance catalog metadata is not retained as the v2 default. |
| `*.string.json` | Partial readonly record struct; `Value`; optional additional properties and regex constants; constructor and `From`; parse APIs; optional `GenerateRandom`; equality, hashing and ordering; JSON and type converters; optional EF value converter | Migrate to atomic values. Random generation and framework converters are opt-in backend capabilities, not core semantics. Legacy additional-property hooks require explicit migration. |
| `*.guid.json` | Partial readonly record struct; `Value`, `Empty`, `GenerateNew`, constructors and `From`; string/span parse APIs; equality, hashing, ordering and formatting; JSON and type converters; optional EF value converter | Migrate to atomic values. GUID generation and formatting choices are explicit capabilities. |
| `*.fastid.json` | Partial readonly record struct over `Incursa.FastId`; `FastId`, numeric `Value`, `Empty`, `GenerateNew`, constructors and `From`; string/span parse APIs; equality, hashing and ordering; JSON and type converters; optional EF value converter | Optional integration. It is not BCL-only and remains supported only through an explicit Incursa.FastId integration profile or companion package. Portable atomic semantics must not require FastId. |
| `*.multi.json` | Partial readonly record struct; typed part properties and constructor; separator/bookend/regex constants; scalar `Value`; `From`, `Parse`, `TryParse`; equality, hashing and ordering; JSON and type converters; optional EF value converter | Migrate to composite values. Legacy delimiter behavior is preserved only through an explicit compatibility profile; new definitions use typed parts and canonical encoding rules. |
| `*.dto.json`, `*.entity.json` | Partial record class or record struct; generated properties and nested entities; optional `Create`; static FluentValidation validator; `Validate` and `GetValidationResult`; generated validator subclass and partial validation hook | Retire from the v2 core. Freeze the current legacy generator until the dedicated retirement/migration task decides removal. Do not add DTO or mapping semantics to the language-neutral value compiler. |
| `app-definitions.json` plus configured XML patterns, normally `*.page.xml` | CLI validation/materialization; page contract models, page-model bases, UI-engine interfaces, registration/route helpers, and manifests through `validate`, `generate --write`, and `generate --check` | Keep as an isolated legacy application-generation adapter. Reuse shared deterministic infrastructure where practical, but do not let page-feature semantics dictate the core IR. Expansion requires a separate product decision. |
| `*_generate.xml` | Included as an AdditionalFile by package props, but no active incremental generator selects it | Retire or explicitly quarantine through the dormant-surface task. It is not a supported v2 input. |
| `*.fast.json` | Included as an AdditionalFile by package props, but no incremental generator accepts it | Retire the unsupported registration. It must not be silently treated as `*.fastid.json`. |
| Generic-backed generator | A core emitter exists, but the incremental generator has no candidate suffix and produces no output | Retire or quarantine as dormant. Atomic values replace the generic product concept only for deliberately supported semantic scalar kinds. |
| ERP capability and SQL example/schema artifacts | Schemas and examples exist, but there is no active matching incremental input suffix in the package props | Not an active v2 value-family surface. Preserve files until their owning backlog decision; do not infer support from schema presence. |

The XML `GetParams` entry points on several core generators are implementation APIs and test seams, not evidence that arbitrary XML files are active AdditionalFile inputs. The current package registrations, candidate suffixes, and CLI discovery rules are the authoritative active-input inventory.

## Generated API compatibility categories

The current C# APIs map to v2 as follows.

### Keep as semantic requirements

- Named catalog values, deterministic `AllValues`, canonical scalar `Value`, explicit validity, and catalog metadata access.
- Throwing and nonthrowing construction/parsing contracts.
- Canonical `ToString`/format behavior, equality, hashing, and deliberately selected ordering.
- JSON scalar and dictionary-key intent.
- Partial type extensibility for C# consumers, without making partial code part of portable semantics.

### Migrate through capability profiles

- Constructors, `From`, `Create`, `TryCreate`, parse overloads, span interfaces, operators, matching APIs, random/new-value factories, type converters, and representation choices.
- C# target-framework interfaces and attributes.
- Additional properties currently initialized through handwritten processing hooks.
- Delimiter-specific composite APIs and current number-enum matching method expansion.

A backend profile determines which of these APIs appear. The semantic definition records intent, not a C# signature.

### Optional integrations

- Entity Framework value converters.
- FluentValidation.
- Incursa.FastId.
- ASP.NET, OpenAPI, database, and framework-specific converters or attributes.

Core output is BCL-only where the target platform permits it. An integration declares and tests its runtime dependency closure.

### Retire

- Unsupported suffix registrations and empty generator registrations.
- Mutable process-global behavior such as `ValueConverterConfig.IsEnabled`.
- Arbitrary target-language expressions in authoritative definitions.
- Accidental public behavior that relies on default struct values aliasing a first member, internal catalog order, mutable per-instance catalog metadata, or process-local registration order.

## Compatibility and migration contract

Generator v2 may make breaking changes when they correct invalid behavior or materially simplify the durable contract. The following rules apply:

1. Canonical persisted identities do not change silently. A required identity change is a separately reviewed migration with an explicit mapping.
2. Legacy unversioned definitions are never reinterpreted as v2. They are accepted by a named legacy parser/profile, diagnosed as requiring migration, or rejected.
3. Existing suffixes do not acquire new semantics by inference. Versioned definitions select the schema, family, profile, and backend explicitly.
4. A deterministic migration command preserves canonical identities and reports behavior or API changes. It does not overwrite input without explicit authorization.
5. Generated public API compatibility is a C# backend concern. A compatibility profile may retain members while the canonical semantic contract remains language-neutral.
6. Default/invalid behavior, implicit conversions, normalization, parser comparison, and serialization are explicit because changing any of them can alter persisted or accepted data.
7. Source ordering and internal catalog indexes may change. Manifests and serialized output never use them as external identity.
8. Removing a supported legacy surface or changing persisted semantics requires a major package version and migration notes. Additive backend capabilities remain opt-in until their compatibility is qualified.

DTO/entity and app-definition generation remain buildable while their dedicated tasks decide migration or retirement. This temporary support does not promote either surface into the v2 core architecture.

## Backend boundary

A backend receives:

- a supported semantic IR version;
- resolved semantic and capability profiles;
- source maps and stable diagnostics context;
- normalized definitions with stable canonical identities; and
- a deterministic generation selection.

A backend returns artifacts plus manifest entries and diagnostics. It declares supported schema/IR ranges, scalar and exact-number limits, transform forms, identity and locale behavior, serialization capabilities, target versions, and optional integrations. Unsupported semantics are errors unless the selected profile explicitly permits omission; precision, identity, validation, and canonical formatting may never be weakened silently.

Backend lowering owns target-language names, reserved-word escaping, stable collision handling, type representation, imports, module/package layout, interface selection, and framework glue. Canonical definitions own none of those choices.

Every backend must pass the same backend-neutral conformance fixtures for:

- accepted and rejected definitions;
- canonical identity and formatting;
- validation and normalization order;
- parse success and failure;
- equality, ordering intent, and metadata;
- exact and approximate numeric fidelity;
- fixed and affine transforms when claimed;
- aliases, ambiguity, unknown and deprecated identities;
- deterministic diagnostics, artifacts, manifests, and content hashes; and
- explicit unsupported-capability behavior.

C# is the reference backend, not the semantic oracle. TypeScript/JavaScript is the first independent generated backend. Java, SQL, documentation, validation, and later backends consume the same versioned IR and fixture contract when added.

## ReferenceData readiness

The contract supports a deterministic adapter from ReferenceData-owned facts into portable Generator definitions without duplicating facts by language. That adapter may select subsets from large catalogs and resolve a backend profile, but it must preserve canonical and authority-qualified identities, exact arithmetic, provenance references, deprecation/history, and declared semantic incompatibility.

The following remain outside this repository:

- standards catalogs and their source files;
- quantity, dimension, unit, currency, packaging, and industry facts;
- licensing and provenance acquisition decisions;
- cross-authority precedence and domain crosswalks;
- runtime exchange rates and contextual conversion facts; and
- application-specific rounding, ledger, tenant, item, supplier, or contract policy.

Generator fixtures use small synthetic or independently authored values. They prove compiler capability without importing third-party standards data or making Generator implementation depend on the ReferenceData repository.

## Consequences and follow-up

- The versioned schema, backend-neutral engine, authoring frontend, capability-profile, semantic-IR, exact-number/transform, family implementation, fixture, TypeScript/JavaScript, and conformance tasks now have a single compatibility baseline.
- The dormant-surface task owns removal of unsupported registrations and mutable global configuration.
- The documentation and CLI-migration tasks must explain legacy profiles and deterministic migration rather than silently rewriting old definitions.
- A proposal for a fourth family must identify semantics that cannot coherently be represented by catalog, atomic, composite, or reusable IR extensions; show at least two non-domain-specific consumers; define persistence identity; and define backend conformance requirements before implementation begins.

