# Native C# union interoperability

Generator v2 treats unions as a target-language capability, not as a new Incursa type family. Generated catalog, atomic, and composite values can be cases in a native C# 15 union when the consumer targets .NET 11 and selects C# 15. The generator does not define a competing union syntax, runtime representation, or matching API.

## .NET 11 policy

The C# backend may compose generated values with native unions, but the union declaration remains consumer-owned C#. Native unions provide implicit case conversion and compiler-checked exhaustive matching. A generated value retains its own parsing, formatting, equality, and canonical serialization contract when it is used as a case.

`System.Text.Json` serializes the active union case directly. Generated string-backed values use a custom JSON converter, so a multi-case union that includes one may require an explicit `JsonTypeClassifierFactory` to disambiguate incoming JSON tokens. The interoperability fixtures demonstrate this classifier for string and number cases. The default value of a compiler-generated struct union has no active case and serializes as JSON `null`; it is not a generated catalog value.

ASP.NET Core request and response bodies use the same JSON contract. .NET 11 OpenAPI describes native union cases with `anyOf`. Native union support does not imply route, query, form, or header binding support.

Trimming and Native AOT consumers should use `System.Text.Json` source-generation metadata. The qualification fixture first materializes generator output, then builds, trims, and Native-AOT-publishes a consumer that has no analyzer reference. This proves that the emitted C# contract—not a source-generator runtime dependency—is sufficient.

## .NET 10 and older targets

Generator v2 emits no compatibility union and ships no union runtime for .NET 10 or older targets. Consumers that require a union on those targets may select an established library in their own application layer and use generated values as its cases. That choice is outside the language-neutral definition and IR. A later migration to .NET 11 should replace the consumer-owned abstraction with the native union without changing the generated value's canonical persisted identity.

## Persistence and future closed enums

Union case layout, compiler-generated storage, and generated catalog indexes are implementation details. They are never persistence identities. A generated value's canonical serialized identity remains the only persistence contract.

If a future C# release adds native closed enums that can express rich catalog semantics, the C# backend may lower an eligible catalog to that feature only through a versioned capability decision. Such a change must preserve every canonical serialized identity and document source or binary compatibility effects. Native closed enums must not silently reinterpret existing definitions or replace catalog metadata semantics that they cannot represent.

## Qualification coverage

`scripts/test-native-union-interoperability.ps1` verifies on Windows and Linux:

- a generated catalog value as a native union case;
- compiler-checked exhaustive matching;
- canonical `System.Text.Json` serialization and deserialization;
- ASP.NET Core response serialization and OpenAPI `anyOf` output;
- analyzer-free materialized generated C#;
- a trimmed, self-contained materialized consumer; and
- a Native AOT materialized consumer.

The local `-SkipNativeAot` switch is only for hosts missing the platform-native compiler prerequisites. Hosted CI always runs the Native AOT check.
