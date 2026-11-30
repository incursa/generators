# Generator v2 cross-backend conformance

The conformance suite makes the language-neutral definition and its expected semantic results the oracle. C# output is not the oracle for TypeScript/JavaScript, and TypeScript/JavaScript output is not the oracle for C#. A future backend joins the suite by consuming the same definitions and producing the same normalized result document.

## Proving contract

`examples/materialization/definitions` supplies the shared catalog, atomic, and composite definitions. `examples/cross-backend-conformance/expected-results.json` independently states the observable results for canonical identities, parsing success and failure, normalization, validation, metadata, ordering, historical and authority identities, exact values, composite parts, and scalar serialization.

The C# consumer compiles the checked-in `.g.cs` artifacts. The JavaScript consumer executes the checked-in ES2022 `.g.mjs` artifacts with Node. Neither consumer calls generator implementation code at runtime. `scripts/test-cross-backend-conformance.ps1` checks both artifact trees and their manifests for drift, executes both consumers, and compares each result to the independent expected-results contract before comparing them to each other.

The test project also verifies that both backends receive identical backend-neutral definition hashes, semantic hashes, per-definition hashes, and invalid-definition diagnostics. Repeated generations must produce byte-identical manifests and artifact hashes. CI runs the executable suite on Windows and Linux.

Additional checked-in semantic fixtures prove that two quantities may share the same structural dimension while retaining distinct semantic kinds. A paired invalid fixture attempts an unauthorized fixed transform between absolute temperature and temperature interval kinds; both backend pipelines must reject it with the same source-located semantic diagnostic. Provenance references are also compared as catalog metadata rather than treated as backend-only comments.

## Deliberate surface differences

Semantic equivalence does not require identical target-language APIs or memory models:

- C# emits compact value structs; JavaScript emits primitives or frozen objects with module functions.
- C# invalid defaults are zero-initialized structs. JavaScript uses `undefined` where a definition has no valid default.
- Exact decimal and wide-integer values use CLR `decimal`/integral storage in C#. JavaScript uses canonical decimal strings and `bigint` to avoid IEEE-754 loss.
- Consequently, backend-native JSON tokens can differ for exact numeric storage. The canonical textual identity and round-trip meaning must agree; the suite compares those normalized semantics and separately exercises scalar JSON where the representation is shared.
- Backend naming comes from validated backend profiles and is not part of persistence identity.

These differences are lowering decisions. They must not change canonical identity, validation, normalization, ordering, metadata, or diagnostic meaning.

## Capability differences

The exact-number fixture includes reduced rational values, coefficient/scale decimals, fixed transforms, and affine transforms. The TypeScript/JavaScript backend emits exact immutable descriptors. The C# backend currently declines transform emission with capability diagnostics and no artifacts. That is conformant: unsupported semantics must be diagnosed, never rounded, truncated, or silently omitted.

The same rule applies to Java, SQL, and later backends. A backend may expose a capability only after it passes the shared semantic fixtures; target-language conveniences remain additional surface tests rather than replacements for this contract.
