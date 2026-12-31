# Fdw.Data.Importers.Abstractions

Contracts for importing external data into FDW containers.

Implementations live in the sibling packages; this one holds the interfaces, base types and models they agree on, so a consumer can depend on the contract without taking the implementation.

## Interfaces (4)

| Type | Kind | Purpose |
|---|---|---|
| `ISchemaImporter` | interface | Base interface for schema importers that discover schema from external sources. Implementations… |
| `ISchemaImporter<TConfiguration, TDataStore>` | interface | Schema importer with a strongly-typed importer configuration and data store configuration. |
| `ISchemaImporterResultCode` | interface | Interface for Schema Importer result codes. |

## Base types (4)

| Type | Kind | Purpose |
|---|---|---|
| `SchemaImporterBase<TConfig, TDataStore>` | class | Base class for schema importer implementations. |
| `SchemaImporterResultCodeBase` | class | Base class for Schema Importer result codes. |
| `SchemaImporterResultCodes` | class | TypeCollection for Schema Importer result codes. Codes use the categorized-number catalog scheme (Id ==… |
| `SchemaImporters` | class | TypeCollection for schema importers. Implementations use [TypeOption(typeof(SchemaImporters), "name",… |

## Models and supporting types (8)

| Type | Kind | Purpose |
|---|---|---|
| `ImportFailedCode` | class | Import operation failed. |
| `ImportedContainer` | class | Imported Container (table, endpoint, file, etc.). |
| `ImportedDataStore` | class | Imported DataStore configuration. |
| `ImportedField` | class | Imported Field (column, property, etc.). |
| `SchemaImportResult` | class | Result of a schema import operation. |
| `SchemaImporterOptions` | class | Options for schema import operations. |
| `SourceRequiredCode` | class | Source was null or empty. |

## Installation

```bash
dotnet add package Fdw.Data.SchemaImporters.Abstractions --prerelease
```

## Dependencies

`Fdw.Collections` · `Fdw.Data.Abstractions` · `Fdw.Results` · `Fdw.Services.Connections`

Build-time only (generators and analyzers, not runtime dependencies): `Fdw.Collections.SourceGenerators`

---

Part of **[FractalDataWorks](https://github.com/CyberdyneDevelopment/FractalDataWorks)** `1.0.0-rc.1`. Licensed under Apache-2.0.

<!-- generated from source at 4d75c3fab on 2026-08-04 by a script that is not kept; edit by hand, nothing regenerates it -->
