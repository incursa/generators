; Unshipped analyzer release
; https://github.com/dotnet/roslyn/blob/main/src/RoslynAnalyzers/Microsoft.CodeAnalysis.Analyzers/ReleaseTrackingAnalyzers.Help.md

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
