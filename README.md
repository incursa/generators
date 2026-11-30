# Incursa.Generators

This repository now contains two generation approaches:

- [`src/Incursa.Generators`](/C:/src/incursa/generators/src/Incursa.Generators): Roslyn source generators for project-local JSON/XML driven type generation.
- [`src/Incursa.Generators.Tool`](/C:/src/incursa/generators/src/Incursa.Generators.Tool): the deterministic .NET tool for portable definition validation/migration and explicit app-definition generation.

The deterministic tool exists for scenarios where generated outputs should be explicit, versionable, and able to target multiple projects without hidden build-time orchestration.

Start here for the new tool:

- [`docs/app-definitions-tool.md`](/C:/src/incursa/generators/docs/app-definitions-tool.md)
- [`docs/app-definitions-tool-design.md`](/C:/src/incursa/generators/docs/app-definitions-tool-design.md)
- [`docs/generator-v2-cli.md`](docs/generator-v2-cli.md)
- [`docs/generator-v2-materialization.md`](docs/generator-v2-materialization.md)
- [`docs/generator-v2-typescript-javascript.md`](docs/generator-v2-typescript-javascript.md)
- [`docs/guides/analyzers-and-code-fixes.md`](docs/guides/analyzers-and-code-fixes.md)
- [`docs/reference-data-readiness-fixtures.md`](docs/reference-data-readiness-fixtures.md)
- [`docs/architecture/generator-v2-quantity-semantics.md`](docs/architecture/generator-v2-quantity-semantics.md)
- [`docs/architecture/generator-composition-and-aot.md`](docs/architecture/generator-composition-and-aot.md)
- [`docs/testing-operating-model.md`](/C:/src/incursa/generators/docs/testing-operating-model.md)
- [`docs/nuget-releases.md`](docs/nuget-releases.md)
- [`examples/AppDefinitions/app-definitions.json`](/C:/src/incursa/generators/examples/AppDefinitions/app-definitions.json)

See [`LICENSE`](/C:/src/incursa/generators/LICENSE) and [`NOTICE`](/C:/src/incursa/generators/NOTICE) for licensing and attribution information.
