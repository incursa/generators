# Generator v2 rich-catalog behavior

Rich catalogs keep identity, discovery, history, and presentation as separate language-neutral concepts. A member has exactly one canonical `identity`; only that value is emitted by formatting and serialization. `parseAliases` are accepted by ordinary parsing, `searchAliases` are discovery terms, `historicalIdentities` are accepted only by explicit history resolution, `display` is presentation text, and the definition-object key is the portable member name. The provisional `aliases` property remains a compatibility spelling for `parseAliases`; using both is diagnosed.

Normalization applies to canonical identities, parse aliases, and historical resolution according to the catalog's ordinal comparison and optional trim policy. Canonical and parse-token collisions are errors. Historical identities may not collide with another member's current or historical identity. Authority-qualified identity tuples are unique across members. Search terms may intentionally overlap: `Search` returns every match and `TrySearchSingle` fails for zero or multiple matches instead of selecting by definition order. Authority precedence and domain conflict resolution remain ReferenceData or application concerns.

Deprecation is member state. A `replacedBy` link is valid only for a deprecated member, targets a declared canonical identity, and cannot form a cycle. `Replacement` returns the declared target without changing equality or serialization of the deprecated value. At most one member may declare `unknown: true`; it is an ordinary checked-in canonical member. Unrecognized runtime input never becomes that member implicitly.

## C# matching profile

Catalogs with 25 or fewer members receive exhaustive `Switch` and `Map` overloads with one handler parameter per member. Adding or removing a member changes that generated signature, so stale call sites fail with an ordinary compiler diagnostic; no runtime default branch can hide the change. This compiler-enforced contract avoids a Roslyn Workspaces/code-fix dependency in the core analyzer package. IDEs can apply their normal missing-argument actions, while a future companion analyzer package may offer richer domain-specific fixes without changing generated runtime semantics.

Every catalog also receives `SwitchDefined` and `MapDefined`, with explicit defined and undefined handlers. Catalogs above the threshold expose only these bounded overloads so source size and downstream compilation do not grow quadratically with one delegate parameter per member. Domain dispatch for large catalogs belongs in partial code or application-owned tables.

## Flags and sets

Ordinary rich catalogs never acquire bitwise behavior merely because their canonical storage is integral. Flag/set semantics require a separately versioned portable contract covering atomic flags, permitted composites, unknown-bit policy, canonical ordering, parsing, and serialization. Until that contract is introduced, flags are outside the catalog profile and a backend must not infer `[Flags]`, bitwise operators, or set validity. This keeps scalar catalog persistence and matching unambiguous across languages.

## Compatibility and persistence

Existing v2 `aliases` definitions retain parse-alias behavior. Legacy generator families are unchanged. Generated internal indexes remain compact implementation details; canonical identity is the only persistence contract. Search, historical resolution, authority resolution, replacement traversal, and partial extensions do not enlarge a generated instance.
