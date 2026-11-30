# Generator v2 deterministic engine

The backend-neutral engine in `Incursa.Generators.Engine` owns stable inputs, capability negotiation, orchestration, artifact ordering, content hashes, manifests, and materialization. It targets `netstandard2.0` and contains no Roslyn, C# syntax, reflection, or target-language templates.

Frontends implement `IDefinitionFrontend<T>` and return a versioned semantic document with a canonical representation. Backends implement `IGenerationBackend<T>`, declare their capabilities, and return artifacts. The engine refuses unsupported required capabilities before parsing or emission, orders diagnostics and artifacts deterministically, rejects duplicate output paths, and records SHA-256 hashes for definitions, semantic IR, and outputs.

`RoslynIncrementalGenerationAdapter<T>` implements `IIncrementalGenerator`, discovers configured `AdditionalFiles`, creates stable immutable engine inputs with value equality, executes the shared pipeline, and reports its diagnostics. Packaged build props expose `ProjectDir` so absolute Roslyn paths become project-relative logical paths before hashing. `RoslynArtifactDelivery` derives collision-stable hint names from the full relative artifact path. `ArtifactMaterializer` is the write/check adapter. Both consume the same `GenerationResult`; delivery policy rejects compiling one selection through both routes. Materialization owns only paths recorded in its manifest and rejects paths that escape the configured output directory. Requests may select explicit discovered logical paths; an unknown selection is a stable diagnostic and the effective input hash covers only the selected inputs.

Engine source locations use logical paths plus optional one-based line and column values. The Roslyn adapter projects primary and related locations into compiler diagnostics; JSON-pointer-to-line mapping remains the responsibility of the definition frontend that parsed the source.

The portable JSON frontend now supplies strict, normalized authoring documents over these contracts; the semantic-IR task maps those documents into the full versioned semantic model. Family and target-language backends then consume only validated IR. Existing legacy generators remain unchanged until their family migration tasks, preserving current generated output.

The engine is packaged beside the Roslyn analyzer assembly, while its APIs create no dependency in generated consumer code.
