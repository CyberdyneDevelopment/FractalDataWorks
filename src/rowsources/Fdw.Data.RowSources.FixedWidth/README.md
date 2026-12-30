# Fdw.Data.RowSources.FixedWidth

A row source for fixed-width records.

## Options (2)

| Type | Kind | Purpose |
|---|---|---|
| `FixedWidthRowSourceType` | class | TypeOption for fixed-width (fixed-length) stream row sources, backed by RecordParser. |
| `FixedWidthRowWriterType` | class | TypeOption for fixed-width (fixed-length) row writers, backed by RecordParser. The write-side mirror of . |

## Readers and writers (2)

| Type | Kind | Purpose |
|---|---|---|
| `FixedWidthStreamRowSource` | class | Streaming fixed-width row source backed by RecordParser's fixed-length raw reader. |
| `FixedWidthStreamRowWriter` | class | Writes flat name/value rows as fixed-width text. |

## Installation

```bash
dotnet add package Fdw.Data.RowSources.FixedWidth --prerelease
```

## Dependencies

`Fdw.Data.RowSources` · `Fdw.Data.RowSources.Abstractions` · `Fdw.Data.RowSources.FixedWidth.Abstractions`

Build-time only (generators and analyzers, not runtime dependencies): `Fdw.Collections.SourceGenerators`

---

Part of **[FractalDataWorks](https://github.com/CyberdyneDevelopment/FractalDataWorks)** `1.0.0-rc.1`. Licensed under Apache-2.0.

<!-- generated from source at 4d75c3fab on 2026-08-04 by a script that is not kept; edit by hand, nothing regenerates it -->
