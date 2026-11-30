# Incursa.Generators.Tool

`Incursa.Generators.Tool` is the deterministic .NET tool for retained XML app-definition generation and portable Generator v2 definition validation, explanation, and migration.

The first supported scenario is application/page-feature generation around the UI engine pattern:

- page contract models
- UI engine interfaces
- Razor `PageModel` adapter bases
- registration helpers

Commands:

```text
incursa-appdefs validate --config <path>
incursa-appdefs generate --config <path> --write
incursa-appdefs generate --config <path> --check
incursa-appdefs validate --input <file-or-directory>
incursa-appdefs explain --input <file-or-directory>
incursa-appdefs migrate --input <legacy-file> --output <v2-file> [--force]
incursa-appdefs generate --input <file-or-directory> --output <directory> (--write | --check) [--include <logical-path>]...
```

Local pack and install:

```powershell
dotnet pack C:\src\incursa\generators\src\Incursa.Generators.Tool\Incursa.Generators.Tool.csproj -c Debug -o C:\src\incursa\generators\nupkgs-test
dotnet tool install Incursa.Generators.Tool --tool-path C:\src\incursa\generators\.tools --add-source C:\src\incursa\generators\nupkgs-test
```

Ownership and cleanup:

- every generated file carries deterministic ownership metadata
- unfiltered `--check` fails on orphaned generated files
- unfiltered `--write` removes orphaned generated files owned by the tool
- handwritten files are never deleted
- portable validation uses the same semantic IR pipeline and source diagnostics as build-time generation
- migration never overwrites differing output without `--force` and refuses legacy behavior it cannot preserve safely
- portable materialization and Roslyn generation share the runtime-light C# backend
- `--backend typescript-javascript` materializes dependency-free ES2022 modules and matching `.g.d.mts` declarations from the shared semantic IR
- portable manifests pin selection, versions, and hashes without timestamps or machine paths

Exit codes are `0` for success/help, `1` for command or validation failure, and `2` for invalid arguments. See `docs/generator-v2-cli.md` in the repository for the migration matrix and compatibility boundaries.

See the repository docs and examples for the full config shape and sample XML definitions.
