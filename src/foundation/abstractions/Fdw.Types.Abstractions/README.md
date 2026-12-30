# Fdw.Types.Abstractions

`ITypesProvider`: the contract for reading and writing TypeCollection metadata to a database.

On the 2.0 line that is all this package declares. The collection kinds and the metadata types it reads and writes (`TypeCollectionMetadata`, `TypeOptionMetadata`, `TypePropertyMetadata`) are declared in Fdw.Abstractions, namespace `Fdw.Types` unchanged (FDW-8476), and this package references it, so a consumer sees them as before.

## Interfaces (1)

| Type | Kind | Purpose |
|---|---|---|
| `ITypesProvider` | interface | Provider for reading and writing TypeCollection metadata to a database. |

The collection kinds (`CollectionKinds`, `ICollectionKind`, `CollectionKindBase` and its six kinds) and the metadata types (`TypeCollectionMetadata`, `TypeOptionMetadata`, `TypePropertyMetadata`) keep the namespace `Fdw.Types` and are declared in **Fdw.Abstractions** on the 2.0 line (FDW-8476): every generated TypeCollection names them, and the result collections are generated there.

## Installation

```bash
dotnet add package Fdw.Types.Abstractions --prerelease
```

## Dependencies

`Fdw.Abstractions` · `Fdw.Collections`

---

Part of **[FractalDataWorks](https://github.com/CyberdyneDevelopment/FractalDataWorks)** `1.0.0-rc.1`. Licensed under Apache-2.0.

<!-- generated from source at 4d75c3fab on 2026-08-04 by a script that is not kept; edit by hand, nothing regenerates it -->
