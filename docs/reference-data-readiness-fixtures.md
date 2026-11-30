# ReferenceData-readiness fixtures

The checked-in files under `examples/materialization` are synthetic, language-neutral proving fixtures. They do not reproduce or claim authority for ISO, UCUM, QUDT, UN/CEFACT, or any other standards catalog.

The fixture set covers:

- a currency-like closed catalog with canonical and authority-qualified identities, aliases, historical identities, deprecation/replacement, an explicit unknown member, catalog-backed metadata, and a namespaced custom value;
- distinct decimal length and area atomic values with non-negative validation;
- duration, Boolean, integer, GUID, and normalized string atomic values; and
- a versioned, escaped, scalar composite identity.

`ReferenceDataReadinessFixtureTests` sends the same definitions through the shared deterministic engine and all three Roslyn adapters, requires byte-identical generated payloads, compiles and executes both the source-generated and checked-in materialized sources, and verifies their runtime semantics. The TypeScript/JavaScript package consumer lowers the same definitions into ESM modules and declarations, type-checks them with TypeScript, and executes them with Node.js. The checked-in C# manifest and generated files remain the public-output snapshots. The blocking lane runs `generate --check` over them, so definition, source, scope, or manifest drift fails CI.

The exact-number proving fixture separately preserves reduced rational values, exact decimal coefficient/scale pairs, and affine scale/offset values in semantic IR. The current C# backend does not claim transform emission. It must therefore return actionable capability diagnostics and no artifacts; it may not round, approximate, or silently discard the transforms. The TypeScript/JavaScript backend consumes these contracts as exact immutable descriptors and uses `bigint` or canonical strings where JavaScript `number` would lose precision.

Length and area are deliberately separate generated types. The fixture proves type-level incompatibility but does not claim a dimension algebra or authorize implicit conversions. Quantity dimensions, kinds, and conversion compatibility require an explicit reusable semantic contract before ReferenceData can depend on them; they must not be inferred from type names or standards data.

Canonical string identities are persistence contracts. Generated indexes, definition ordering, and backend-specific names are not persistence contracts.

The executable C#/JavaScript comparison and its backend-neutral oracle are documented in [Generator v2 cross-backend conformance](generator-v2-cross-backend-conformance.md).
