; Shipped analyzer releases
; https://github.com/dotnet/roslyn/blob/main/src/RoslynAnalyzers/Microsoft.CodeAnalysis.Analyzers/ReleaseTrackingAnalyzers.Help.md

## Release 4.0.0

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
BG001 | IncursaGenerators | Error | Generator failure
BG002 | IncursaGenerators | Warning | Input skipped
BG003 | IncursaGenerators | Warning | Duplicate generated hint name
BG004 | IncursaGenerators | Error | Definition validation failure
BG005 | IncursaGenerators | Error | Missing required property
BG006 | IncursaGenerators | Warning | Definition validation warning
BG007 | IncursaGenerators | Error | Invalid generator option
BG008 | IncursaGenerators | Error | Legacy runtime integration not explicitly enabled
BG009 | IncursaGenerators | Error | Enabled runtime integration dependency missing
IGV1001 | Incursa.Generators.Usage | Warning | Invalid default instance of a Generator v2 value
IGV1002 | Incursa.Generators.Usage | Warning | Direct construction bypasses generated validation
IGV1003 | Incursa.Generators.Usage | Warning | Unsafe implicit conversion involving a generated value
IGV1004 | Incursa.Generators.Usage | Warning | Incomplete closed-catalog match
IGV1005 | Incursa.Generators.Usage | Error | Generated type extension is missing partial
IGV1006 | Incursa.Generators.Usage | Warning | Statically detectable Generator v1 parsing pattern
