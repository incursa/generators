# Generated value semantics

The current C# generators expose deliberate closed-catalog and open-value profiles. These rules remove accidental default-value aliases without using process-local registration or internal indexes as persistent identities.

## Closed number-backed catalogs

`*.number_enum.json` accepts `sbyte`, `byte`, `short`, `ushort`, `int`, `uint`, `long`, and `ulong` identities. Every declared identity must fit the selected type and be unique. Generated instances store only a four-byte catalog index; numeric identities and display names live in static tables.

- `default(T).IsDefined` is `false` and accessing `Value` or `DisplayName` throws `InvalidOperationException`.
- Named members use nonzero internal indexes. A declared member named `None`, including one with numeric identity zero, remains distinct from the invalid default.
- `AllValues` contains declared members only. `TryFromValue`, parsing, JSON, and type conversion reject undeclared identities.
- Invalid values sort before declared values and have hash code zero. Declared values compare by their exact numeric identity.
- JSON reads and writes the selected integral type directly, including full-range `long` and `ulong` values, and supports dictionary property names.
- The exact declared number is the persistence identity. Definition order and the generated index are implementation details.

This is an intentional breaking correction for number-backed definitions that previously relied on `default(T)` aliasing the first member, accepted an undeclared value through `FirstOrDefault`, or serialized integral values through `double`.
`AllValues` is now an `IReadOnlyList<T>` in deterministic definition order rather than an `IReadOnlySet<T>`; callers that require set operations should construct a set explicitly from the declared list.

## Open invalid-default values

String-backed (`*.string.json`) and composite (`*.multi.json`) values use an invalid-default profile.

- `default(T).IsDefined` is `false`.
- Accessing the canonical `Value` or serializing an invalid value fails deterministically.
- `TryParse` failure returns `false` and leaves the out value as the invalid default.
- Equality, ordering, and hashing use the canonical ordinal string; invalid values sort before defined values and hash to zero.
- A successful parse or typed composite construction produces the canonical persistent string. No undeclared value obtains an identity through runtime registration.

Configured validation still determines which runtime strings are accepted. Type converters throw `FormatException` for invalid strings instead of silently returning `default`.

## Open storage-default values

GUID-backed values deliberately treat `Guid.Empty` as defined: `default(T) == T.Empty` and `default(T).IsDefined` is `true`. The optional FastId integration follows the same contract for `FastId.Empty`. Invalid textual conversion throws `FormatException`; it does not become the empty value.

These profiles are explicit compatibility behavior for scalar storage where the backing type already has a stable empty identity. They do not create a closed catalog or restrict other valid GUID/FastId values.

## Shared rules

- Canonical string, numeric, GUID, or encoded values are persistence identities. Generated indexes, field layout, source order, and runtime construction order are not.
- JSON and type conversion never turn invalid input into a valid first or empty member unless the canonical input itself denotes that declared/storage-default identity.
- Equality, ordering, hashing, formatting, JSON, and type conversion operate on the same canonical identity.
- Generated types remain partial. Handwritten helpers may extend their API, but extensions do not change the canonical identity contract.
- Entity Framework and FastId remain optional integration capabilities. Core string, number, GUID, and composite output is BCL-only.

Generator v2 portable definitions model these choices as language-neutral semantic profiles. The legacy file suffixes documented here are C# authoring frontends and are not themselves the portable semantic schema.
