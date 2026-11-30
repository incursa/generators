# Incursa.Generators

Generator v2 is a language-neutral definition compiler for catalogs, atomic values, and composite values. Its portable JSON definitions can feed C# source generation, deterministic C# materialization, or TypeScript/JavaScript materialization.

- [`src/Incursa.Generators`](src/Incursa.Generators): Roslyn source generators for supported project-local JSON definitions.
- [`src/Incursa.Generators.Tool`](src/Incursa.Generators.Tool): the deterministic .NET tool for portable definition validation, migration, and materialization.

The deterministic tool exists for scenarios where generated outputs should be explicit, versionable, and able to target multiple projects without hidden build-time orchestration.

Start with the [Generator v2 consumer guide](docs/guides/generator-v2-consumer-guide.md). It explains family selection, portable authoring, backend capabilities, delivery modes, runtime integrations, and the ReferenceData ownership boundary.

Existing consumers should review the [4.0.0 migration guide](docs/guides/migrating-to-generator-v2.md) before changing package versions.

Detailed references:

- [`docs/app-definitions-tool.md`](docs/app-definitions-tool.md)
- [`docs/app-definitions-tool-design.md`](docs/app-definitions-tool-design.md)
- [`docs/generator-v2-cli.md`](docs/generator-v2-cli.md)
- [`docs/generator-v2-materialization.md`](docs/generator-v2-materialization.md)
- [`docs/generator-v2-typescript-javascript.md`](docs/generator-v2-typescript-javascript.md)
- [`docs/guides/analyzers-and-code-fixes.md`](docs/guides/analyzers-and-code-fixes.md)
- [`docs/reference-data-readiness-fixtures.md`](docs/reference-data-readiness-fixtures.md)
- [`docs/architecture/generator-v2-quantity-semantics.md`](docs/architecture/generator-v2-quantity-semantics.md)
- [`docs/architecture/generator-composition-and-aot.md`](docs/architecture/generator-composition-and-aot.md)
- [`docs/testing-operating-model.md`](docs/testing-operating-model.md)
- [`docs/nuget-releases.md`](docs/nuget-releases.md)
- [`examples/v2`](examples/v2)

See [`LICENSE`](LICENSE) and [`NOTICE`](NOTICE) for licensing and attribution information.
