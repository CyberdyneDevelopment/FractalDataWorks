### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
TC013 | TypeCollection | Info | TypeOption Id cannot be read at compile time, so TC008 does not check it (FDW-4045)
TC015 | TypeCollection | Warning | DeclaredTypeOptionIdAttribute is missing, so no type option is published as an assembly attribute (FDW-5893)
TC016 | TypeCollection | Error | TypeOption name is not a C# identifier, so no member is generated for it (FDW-9813)
TC017 | TypeCollection | Error | Two options of a collection have the same generated Id (FDW-9874)
TC018 | TypeCollection | Error | A collection's base or interface type cannot be found (FDW-3499)
ST007 | ServiceType | Error | Implementation name is not a C# identifier, so no member is generated for it (FDW-9813)
