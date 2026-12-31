# Message code splits (FDW-6952)

Four coded messages and one result code each carried several failure reasons as text, so one code covered different failures. Each reason
now has its own coded message in the Validation category (2xxxx, HTTP 400). A consumer that matches on an old code must match the new ones.
The old codes are gone. This follows [FDW-6637](code-splits-FDW-6637.md), which split the upsert and bulk update options.

## CMDDATA-62024 `CommandOptionsLog.SoftDeleteOptionsInconsistent` (soft-delete options)

The options' own check and their mode's (`SoftDeleteOptions.FirstProblem`, `ISoftDeleteMode.Problem`):

| New code | Method (`SoftDeleteOptionsLog`) | Reason |
|---|---|---|
| CMDDATA-22080 | `FlagColumnUnnamed` | no deleted-flag column |
| CMDDATA-22081 | `DeletedAtColumnBlank` | the deleted-at column is blank |
| CMDDATA-22082 | `ModeUnknown` | the mode is not a soft-delete mode |
| CMDDATA-22083 | `MarkerNotTaken` | a marker on a mode that takes none (FilterMatches, AbsentFromSource, AbsentFromStage) |
| CMDDATA-22084 | `SourceSetNotTaken` | a source set on a mode that takes none (FilterMatches, MarkerMatches) |
| CMDDATA-22085 | `StageNotTaken` | an AbsentFromSource soft delete given a stage |
| CMDDATA-22086 | `SourceSetGivenForStage` | an AbsentFromStage soft delete given a source set |
| CMDDATA-22087 | `SourceSetMissing` | an AbsentFromSource soft delete with no source set |
| CMDDATA-22088 | `SourceSetKeysMissing` | the source set has no key column |
| CMDDATA-22089 | `StageMissing` | an AbsentFromStage soft delete with no stage |
| CMDDATA-22090 | `StageContainerMissing` | the stage has no container |
| CMDDATA-22091 | `StageKeyColumnUnnamed` | the stage has no stage key column |
| CMDDATA-22092 | `StageKeyMissing` | the stage has no stage key |
| CMDDATA-22093 | `StagedKeysMissing` | the staged key set has no key column, or a blank one |
| CMDDATA-22094 | `StagedRowsMissing` | the stage states fewer than one staged row |
| CMDDATA-22095 | `MarkerIncomplete` | a MarkerMatches soft delete with no marker column or value |

A connection's check of the options against its target:

| New code | Method (`SoftDeleteOptionsLog`) | Reason |
|---|---|---|
| CMDDATA-22096 | `ColumnNotDeclared` | the container does not declare a soft-delete column |
| CMDDATA-22097 | `ColumnComputed` | a soft-delete column is computed |
| CMDDATA-22098 | `FlagColumnIsIdentity` | the deleted-flag column is an identity column |
| CMDDATA-22099 | `AbsentSetOnUpdate` | an update carries a soft delete by absent keys (SQL Server) |
| CMDDATA-22100 | `AbsentSetNotSupported` | the kind cannot stage the keys to compare against (PostgreSQL, SQLite) |
| CMDDATA-22101 | `ColumnNameUnsafe` | a soft-delete column name is not safe to quote (SQL Server) |
| CMDDATA-22102 | `StageNotTable` | the stage container is not a database table (SQL Server) |
| CMDDATA-22103 | `StageColumnNameUnsafe` | a stage column name is not safe to quote (SQL Server) |
| CMDDATA-22104 | `StageColumnNotDeclared` | the stage container does not declare a key or stage key column (SQL Server) |

Before, SQL Server answered MSSQL-21007 `InvalidSoftDeleteOptions` with the reason as a detail, and PostgreSQL and SQLite threw, so the
caller saw `DeleteTranslationFailed` with the reason in the exception text. All three now answer the messages above. MSSQL-21007 is gone.

## CMDDATA-62026 `CommandOptionsLog.BulkDeleteOptionsInconsistent` (bulk delete options)

| New code | Method (`BulkDeleteOptionsLog`) | Reason |
|---|---|---|
| CMDDATA-22110 | `KeyColumnsMissing` | no key column |
| CMDDATA-22111 | `KeyColumnUnnamed` | a key column with no name |
| CMDDATA-22112 | `KeyColumnListedTwice` | a key column listed twice |
| CMDDATA-22113 | `ColumnNotDeclared` | the container does not declare a key column |
| CMDDATA-22114 | `ColumnNameUnsafe` | a key column name is not safe to quote (SQL Server) |
| CMDDATA-22115 | `AbsentSetRefused` | a bulk delete carries a soft delete by absent keys (SQL Server) |

## MSSQL-21015 `MsSqlBulkDeleteTranslatorLog.Refused` (SQL Server bulk delete)

| New code | Method | Reason |
|---|---|---|
| CMDDATA-22114 | `BulkDeleteOptionsLog.ColumnNameUnsafe` | a key column name is not safe to quote |
| CMDDATA-22115 | `BulkDeleteOptionsLog.AbsentSetRefused` | a soft delete by absent keys |
| MSSQL-21040 | `MsSqlRowStagingLog.RowColumnMissing` | a source row has no value for a staged column |
| MSSQL-21041 | `MsSqlRowStagingLog.BinaryColumn` | a staged column is binary |

## MSSQL-21014 `MsSqlBulkUpdateTranslatorLog.Refused` (SQL Server bulk update)

| New code | Method | Reason |
|---|---|---|
| CMDDATA-22076 | `BulkUpdateOptionsLog.ColumnNameUnsafe` | a column name is not safe to quote |
| MSSQL-21040 | `MsSqlRowStagingLog.RowColumnMissing` | a source row has no value for a staged column |
| MSSQL-21041 | `MsSqlRowStagingLog.BinaryColumn` | a staged column is binary |

A bulk update or bulk delete whose soft-delete options are refused answers the soft-delete codes above.

## MSSQL-21006 `InvalidUpsertOptions` (SQL Server upsert)

A source row the upsert cannot stage now answers MSSQL-21040 or MSSQL-21041 instead of MSSQL-21006 with the reason as a detail. MSSQL-21006
now answers only a batch whose value source cannot be rendered.

## PIPELINERUN-20224 `PipelineRunLog.LoadOptionsRefused` (pipeline loads)

An upsert, update, delete or soft-delete load, and the sweep of a load that stages its keys, whose options the command layer refuses now
answers the command layer's own message first: CMDDATA-22050..22068 (upsert), 22070..22076 (bulk update), 22080..22095 (soft delete) or
22110..22112 (bulk delete). That message classifies the failure. PIPELINERUN-20224 follows it to say which load, and no longer carries the
reason as text.
