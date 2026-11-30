# Generator v2 diagnostics

Diagnostic IDs are public compatibility identifiers. Their severity and meaning do not change after release; a meaning change requires a new ID. Message arguments, paths, and source spans may become more precise without changing the ID. The engine orders diagnostics by normalized logical path, JSON pointer, and ID so repeated and cross-platform builds are stable.

External JSON locations carry a logical path, RFC 6901 pointer, one-based line and column, and a UTF-16 token span. The Roslyn adapter resolves that location against the original `AdditionalText`, reports the physical source path, and preserves related locations. Malformed JSON points at the parser failure position. XML application-definition diagnostics retain `IXmlLineInfo`; malformed XML uses the `XmlException` line and column. An error prevents backend emission, so invalid definitions cannot contribute generated source.

## Legacy Roslyn generator rules

These descriptors are tracked in `AnalyzerReleases.Unshipped.md` until their first semantic-versioned release.

| ID | Severity | Meaning |
|---|---|---|
| `BG001` | Error | Generator failure or exception. |
| `BG002` | Warning | A discovered definition was skipped. |
| `BG003` | Warning | Two outputs requested the same Roslyn hint name. |
| `BG004` | Error | A legacy definition failed semantic validation. |
| `BG005` | Error | A required legacy property is missing. |
| `BG006` | Warning | A legacy definition has a discouraged configuration. |
| `BG007` | Error | A compiler-visible generator option has an unsupported value. |
| `BG008` | Error | A legacy definition requires an optional runtime integration that was not explicitly enabled. |
| `BG009` | Error | An enabled runtime integration's required type is absent from the consumer compilation. |

## Engine and frontend rules

| ID | Meaning |
|---|---|
| `GENV2001` | The selected backend lacks a required capability. |
| `GENV2002` | A backend emitted duplicate artifact paths. |
| `GENV2003` | An explicitly selected input was not discovered. |
| `GENV2101` | An external definition did not use canonical JSON. |
| `GENV2102` | JSON is malformed. |
| `GENV2103` | The definition root is not an object. |
| `GENV2104` | `schemaVersion` is missing, invalid, or unsupported. |
| `GENV2105` | `family` is missing or unsupported. |
| `GENV2106` | `id` is missing or is not a portable identifier. |
| `GENV2107` | A JSON object repeats a property name. |
| `GENV2108` | Multiple authoring inputs declare the same authoritative definition ID. |
| `GENV2109` | A portable definition contains a target-language-specific property. |
| `GENV2110` | YAML was supplied where canonical JSON is required. |
| `GENV2111` | The family and discovery suffix disagree. |
| `GENV2201` | A capability-profile selection is malformed. |
| `GENV2202` | The selected profile does not apply to the definition family. |
| `GENV2203` | The capability-profile version is unsupported. |
| `GENV2204` | A capability override is unknown. |
| `GENV2205` | A capability override has an incompatible value. |
| `GENV2206` | A requested capability lacks a prerequisite. |
| `GENV2207` | Numeric behavior was requested for a nonnumeric definition. |
| `GENV2208` | Catalog identity/history behavior was requested for another family. |
| `GENV2209` | The retired unversioned `profiles` array was used. |
| `GENV2301` | A semantic property or value is malformed or unknown. |
| `GENV2302` | A required semantic shape is missing or empty. |
| `GENV2303` | A semantic type is unsupported. |
| `GENV2304` | Catalog identities or aliases are ambiguous under normalization. |
| `GENV2305` | A catalog replacement identity does not resolve. |
| `GENV2306` | Normalization is repeated, contradictory, or incompatible with storage. |
| `GENV2307` | A composite part name is duplicated. |
| `GENV2308` | A required positional part follows an optional part. |
| `GENV2309` | An exact-number shape is incomplete or incompatible. |
| `GENV2310` | A generated-definition type reference does not resolve. |
| `GENV2311` | A transform is malformed or uses unsupported vocabulary. |
| `GENV2312` | A transform interval is malformed, empty, or not deterministically orderable. |
| `GENV2313` | An exact or approximate number is incomplete or noncanonical. |
| `GENV2314` | A transform name is duplicated. |
| `GENV2315` | A transform lacks its capability opt-in. |
| `GENV2316` | Transform coefficients or policies are incompatible. |
| `GENV2317` | A transform target does not resolve. |
| `GENV2318` | A transform endpoint is not a numeric atomic definition. |
| `GENV2319` | Catalog metadata is missing, unknown, or incompatible with its declared semantic type. |
| `GENV2320` | Catalog storage or identity is incompatible with the bounded catalog contract. |
| `GENV2321` | Catalog parse, historical, or authority identity roles are malformed or ambiguous. |
| `GENV2322` | More than one catalog member is marked as the explicit unknown value. |
| `GENV2323` | A composite encoding or nullability rule is malformed or ambiguous. |
| `GENV2401` | The backend does not support the semantic IR version. |
| `GENV2402` | The backend has no explicit representation for a used primitive. |
| `GENV2403` | The backend does not support a resolved semantic capability. |
| `GENV2404` | An exact number exceeds backend numeric limits. |
| `GENV2405` | The backend does not support a required exact-number kind. |
| `GENV2406` | The backend does not support a required transform form. |
| `GENV2407` | The backend cannot preserve a required numeric or transform policy. |
| `GENV2408` | The backend lacks a named external-transform evaluator. |
| `GENV2501` | Two portable definition IDs collide after deterministic target-language name lowering. |
| `GENV2502` | The selected atomic default, normalization, or validation contract is incompatible with C# lowering. |
| `GENV2503` | An explicit atomic default cannot be represented by the selected C# storage type. |
| `GENV2504` | An atomic validation rule is invalid or incompatible with the selected storage type. |
| `GENV2521` | A validated input cannot be consumed by the C# catalog backend. |
| `GENV2522` | A catalog semantic option is outside the bounded C# catalog profile. |
| `GENV2531` | Two composite definitions collide after deterministic C# name lowering. |
| `GENV2532` | A composite part cannot be represented by the C# backend. |
| `GENV2533` | A composite definition requires behavior outside the bounded C# profile. |
| `GENV2523` | A catalog member or metadata name cannot be lowered to a distinct, safe C# identifier. |
| `GENV2524` | A catalog metadata type or value has no lossless bounded C# representation. |

`APPDEF001`–`APPDEF009` are application-definition configuration errors, `APPDEF010`–`APPDEF017` are XML discovery/parsing errors, `APPDEF020`–`APPDEF030` are semantic validation errors, and `APPDEF031`–`APPDEF044` are emission, ownership, drift, and command-policy diagnostics. These IDs belong to the separately delivered application-definition tool rather than the Roslyn analyzer release ledger.

## Compatibility policy

Canonical strings and definition IDs remain persistence identities; source offsets and internal catalog indexes do not. Consumers may suppress or promote Roslyn diagnostics by stable ID, but should not parse localized message text. A diagnostic without a source file is reserved for compilation-wide capability or backend failures where no single definition owns the error.
