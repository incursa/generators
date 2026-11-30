# Generator v2 definition CLI

`Incursa.Generators.Tool` is the single command-line package for both the retained app-definition workflow and portable Generator v2 definitions. The installed command remains `incursa-appdefs` for compatibility; a second CLI or parser stack is not introduced.

## Commands

```text
incursa-appdefs validate --input <file-or-directory>
incursa-appdefs explain --input <file-or-directory>
incursa-appdefs migrate --input <legacy-file> --output <v2-file> [--force]
incursa-appdefs generate --input <file-or-directory> --output <directory> (--write | --check) [--backend <csharp|typescript-javascript>] [--include <logical-path>]...
```

Portable directory discovery is recursive and includes only `*.catalog.json`, `*.atomic.json`, and `*.composite.json`. Paths are normalized and sorted before parsing. `validate` runs the same `SemanticIrFrontend` used by build-time generation, so diagnostic IDs, JSON pointers, line/column locations, normalization, reference checks, and semantic rules do not diverge. It prints deterministic input and semantic hashes after success.

Portable materialization and drift checking are documented in [Generator v2 materialized C#](generator-v2-materialization.md).

`generate` defaults to the compatible `csharp` backend. `--backend typescript-javascript` emits dependency-free ES2022 `.g.mjs` modules and matching `.g.d.mts` declarations from the same semantic IR. Its lowering and precision contract is documented in [Generator v2 TypeScript and JavaScript](generator-v2-typescript-javascript.md).

`explain` validates first, then reports each definition's family, schema/IR version, resolved capability profile, and sorted capability settings. It does not emit application source.

The existing app-definition forms remain unchanged:

```text
incursa-appdefs validate --config <path> [--definitions <path>] [--filter <pattern>] [--verbosity <level>]
incursa-appdefs generate --config <path> [--definitions <path>] [--filter <pattern>] (--write | --check) [--verbosity <level>]
```

## Exit codes

| Code | Meaning |
| --- | --- |
| `0` | Help or command completed successfully. |
| `1` | Validation, generation, drift, migration, input I/O, or overwrite protection failed. |
| `2` | Command-line arguments are invalid or incomplete. |

These codes preserve the established tool contract. Diagnostics go to standard error only for errors; successful summaries and non-error diagnostics go to standard output.

## Bounded legacy migration

Migration is explicit and deterministic. It writes UTF-8 without a byte-order mark, normalizes line endings, validates the proposed v2 definition through the shared semantic pipeline, and hashes the result. An existing identical output is an idempotent success. A differing output is never replaced unless `--force` is present.

The automatic mappings are deliberately limited:

| Legacy input | Portable family | Automatic boundary |
| --- | --- | --- |
| `*.enum.json`, `*.string_enum.json` | catalog | Canonical identities, display names, comparison/trim policy, explicit default behavior, and catalog-backed literal metadata are preserved. Handwritten `ProcessValue` properties and documentation require manual migration. |
| `*.number_enum.json` | catalog | Bounded integral identities and display names are preserved. Instance properties require manual migration. |
| `*.guid.json` | atomic | Only definitions with `defaultFormat: true` migrate automatically because portable GUID identity uses canonical `D` formatting. |
| `*.string.json` | atomic | Simple values without regex constants, regex behavior, or handwritten properties migrate automatically. The legacy non-null/non-whitespace rule is retained. |
| `*.multi.json` | composite | Only required positional primitive parts and a one-to-eight-character delimiter migrate automatically. Constants, aliases, custom formats, regexes, null markers, nullable parts, and arbitrary CLR types require manual review. |

The migrator refuses target-language or behavior-bearing fields it cannot translate faithfully. It never evaluates code expressions, rewrites canonical identities, fetches schemas or catalogs, or treats a legacy definition as v2 in place. The output suffix must match the resulting v2 family, and migration does not publish packages or generate source.

Legacy catalog `firstDeclared` default semantics may be represented in portable v2 definitions even when a selected backend profile does not implement them. Backend capability negotiation remains authoritative and will diagnose that profile mismatch; migration does not silently substitute an invalid default.
