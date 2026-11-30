# Generator v2 analyzers and code fixes

`Incursa.Generators` ships consumer diagnostics with the source generator. They identify generated v2 types by the stable `GeneratedCode("Incursa.Generators", "2.x")` marker; user types that merely resemble generated output are not analyzed. Generated source itself is excluded from analysis.

## Rules

| ID | Default | Meaning | Available fix |
|---|---:|---|---|
| `IGV1001` | Warning | `default(T)` creates the deliberately invalid sentinel. | Choose a named catalog value or call `Create`, `TryCreate`, `Parse`, or `TryParse`. |
| `IGV1002` | Warning | Parameterless construction bypasses the generated creation contract. | Use a generated creation or parsing API. |
| `IGV1003` | Warning | A user-declared implicit conversion can hide validation or invalid-default behavior. | Make the conversion explicit or replace it with a named validated method. |
| `IGV1004` | Warning | A switch over a closed catalog has no exhaustive fallback. | Generate named-value guard arms plus an explicit fallback for a switch expression, or add an explicit fallback to a switch statement. |
| `IGV1005` | Error | A handwritten generated-type extension is missing `partial`. | Add the `partial` modifier. |
| `IGV1006` | Warning | A statically detectable v1 `FromName`/`TryFromName` call remains. | Rename the simple call to `Parse`/`TryParse`; review behavior before accepting. |

Definition/schema errors—including duplicate declarations, duplicate canonical identities, incomplete metadata, invalid profile combinations, unsupported capabilities, and malformed definitions—remain source-generator diagnostics because the definition frontend owns their precise file, member, property, and JSON-pointer locations. The usage analyzer does not duplicate or weaken those checks.

The code fixes never edit a canonical identity, validation rule, metadata value, or definition file. Generated match arms deliberately throw `NotImplementedException` until the consumer supplies domain behavior; the final fallback throws `ArgumentOutOfRangeException`.

## Configuration and suppression

All rules use normal Roslyn severity configuration. For example:

```ini
[*.cs]
dotnet_diagnostic.IGV1001.severity = error
dotnet_diagnostic.IGV1004.severity = suggestion
```

Prefer a narrow `#pragma warning disable IGV1001` or `SuppressMessage` with a justification when an invalid sentinel is intentionally tested. Project-wide suppression is appropriate only when the project has an equivalent enforced policy. Compiler-generated files and files carrying a recognized generated-code marker are excluded automatically.

## IDE and command-line behavior

Diagnostics run in Roslyn command-line builds and compatible Visual Studio hosts. The optional code-fix provider is packaged separately from the compiler analyzer so it can use IDE workspace APIs without adding runtime dependencies to generated output. Diagnostic IDs and defaults are tracked in `AnalyzerReleases.Unshipped.md` before release.
