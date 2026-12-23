; Unshipped analyzer release
; https://github.com/dotnet/roslyn-analyzers/blob/main/src/Microsoft.CodeAnalysis.Analyzers/ReleaseTrackingAnalyzers.Help.md

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|------
FDWDT001 | Fdw.DataTests | Error | A listed feature file is not Gherkin
FDWDT002 | Fdw.DataTests | Error | A setting the generator reads is not stated
FDWDT004 | Fdw.DataTests | Error | A listed configurationSchema.json cannot be read
FDWDT005 | Fdw.DataTests | Error | An entry of a listed configurationSchema.json is not complete
