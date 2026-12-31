; Unshipped analyzer changes
; https://github.com/dotnet/roslyn-analyzers/blob/main/src/Microsoft.CodeAnalysis.Analyzers/ReleaseTrackingAnalyzers.Help.md

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
FDWRG001 | Registration | Error | An option without a public parameterless constructor cannot be registered (FDW-3499)
FDWRG002 | Registration | Error | Two [Replaces] attributes name the same type (FDW-3499)
