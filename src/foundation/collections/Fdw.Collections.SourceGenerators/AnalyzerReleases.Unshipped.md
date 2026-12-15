### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
TC013 | TypeCollection | Info | TypeOption Id cannot be read at compile time, so TC008 does not check it (FDW-4045)
TC016 | TypeCollection | Error | TypeOption name is not a C# identifier, so no member is generated for it (FDW-9813)
ST007 | ServiceType | Error | Implementation name is not a C# identifier, so no member is generated for it (FDW-9813)
