# Generator v2 C# emission safety

The C# lowering boundary uses one `CSharpEmission` layer for every value that becomes C# syntax or a Roslyn source identity. Language-neutral definitions and semantic IR do not contain these rules.

The layer provides:

- identifier and namespace validation, including C# keywords, contextual keywords, and Unicode identifiers;
- syntax validation for legacy CLR type names and explicitly supported legacy expression fields;
- escaped string, character, interpolated-string-text, and bounded numeric literals;
- XML documentation encoding with deterministic newline handling;
- path-separator-free generated filenames; and
- collision-resistant, deterministic Roslyn hint names derived from the complete normalized source identity.

Definition values are encoded as data. They are not concatenated into literals, documentation, filenames, or hint names. Legacy definition fields that deliberately describe a CLR type or C# expression are parsed and rejected when they are not valid syntax; they are compatibility frontends and are not part of the language-neutral v2 schema or IR. New v2 capabilities must use structured semantic constructs instead of adding code-expression fields.

The output is culture-independent. Hint names and generated filenames use an ASCII-safe display component, while a stable content hash preserves uniqueness when two inputs normalize to the same display text. Canonical persistence identities remain definition values, never filenames, hint names, or internal indexes.

Tests include fixed hostile examples and a deterministic 500-sample literal fuzz corpus. The same inputs must produce byte-identical source names and content on Windows and Linux.
