# Message code splits (FDW-6637)

Three coded messages each carried several failure reasons as text, so one code covered different failures. Each reason now has its
own coded message in the Validation category (2xxxx, HTTP 400). A consumer that matches on an old code must match the new ones. The
old codes are gone.

## CMDDATA-62023 `CommandOptionsLog.UpsertOptionsInconsistent` (upsert options)

| New code | Method (`UpsertOptionsLog`) | Reason |
|---|---|---|
| CMDDATA-22050 | `KeyColumnsMissing` | no key column |
| CMDDATA-22051 | `WriteColumnsMissing` | no write column |
| CMDDATA-22052 | `ColumnListedTwice` | a column listed twice in the key, compare or write columns |
| CMDDATA-22053 | `MatchColumnNotWritten` | a key or compare column is not a write column |
| CMDDATA-22054 | `VersioningColumnUnnamed` | a versioning column is empty |
| CMDDATA-22055 | `VersioningColumnsNotDistinct` | the versioning columns are not different columns |
| CMDDATA-22056 | `VersioningColumnWritten` | a versioning column is also a write column |
| CMDDATA-22057 | `InsertOnlyRuleIncomplete` | the insert-only rule has no marker column or value |
| CMDDATA-22058 | `ValueSourceColumnWritten` | a value-source column is also a write column |
| CMDDATA-22059 | `ValueSourceRepeated` | a column has more than one value source |
| CMDDATA-22060 | `ValueSourceReadsField` | a value source reads a source field |
| CMDDATA-22061 | `ValueSourcesNotRenderedOnKind` | the connection kind renders no value source (PostgreSQL, SQLite) |
| CMDDATA-22062 | `ColumnNotDeclared` | the container does not declare a column |
| CMDDATA-22063 | `CompareColumnIsKey` | a compare column is also a key column |
| CMDDATA-22064 | `MatchColumnComputed` | a key or compare column is computed |
| CMDDATA-22065 | `CompareColumnIsIdentity` | a compare column is an identity column |
| CMDDATA-22066 | `ColumnNameUnsafe` | a column name is not safe to quote (SQL Server) |
| CMDDATA-22067 | `ValueSourceNotRendered` | a value source cannot be rendered (SQL Server) |
| CMDDATA-22068 | `SequenceOrdersByUnwrittenColumn` | a sequence orders by a column that is not written (SQL Server) |

The SQL Server upsert translators now answer these messages themselves. Before, they answered MSSQL-21006 `InvalidUpsertOptions`
with the reason as a detail; MSSQL-21006 now answers only a batch whose value source cannot be rendered.

## CMDDATA-62025 `CommandOptionsLog.BulkUpdateOptionsInconsistent` (bulk update options)

| New code | Method (`BulkUpdateOptionsLog`) | Reason |
|---|---|---|
| CMDDATA-22070 | `KeyColumnsMissing` | no key column |
| CMDDATA-22071 | `ColumnUnnamed` | a column with no name |
| CMDDATA-22072 | `ColumnListedTwice` | a column listed twice |
| CMDDATA-22073 | `NoColumnSet` | every write column is a key column, so nothing is set |
| CMDDATA-22074 | `ColumnNotDeclared` | the container does not declare a column |
| CMDDATA-22075 | `ColumnNotSettable` | a set column is numbered or computed by the database |

## CATALOG-22741 `GlossaryTermVersionLog.VersionInvalid` (glossary term version)

| New code | Method | Reason |
|---|---|---|
| CATALOG-22742 | `DefinitionEmpty` | the definition is empty |
| CATALOG-22743 | `DefinitionTooLong` | the definition is longer than is kept |
| CATALOG-22744 | `OwnerEmpty` | the owner is empty |
| CATALOG-22745 | `OwnerTooLong` | the owner is longer than is kept |
| CATALOG-22746 | `FormulaTooLong` | the formula is longer than is kept |
| CATALOG-22747 | `StewardTooLong` | the steward is longer than is kept |

## ENDPOINTS-22790 `CalculationVersionLog.VersionInvalid` (calculation version)

| New code | Method | Reason |
|---|---|---|
| ENDPOINTS-22791 | `DescriptionEmpty` | the description is empty |

ENDPOINTS-22792 `DescriptionTooLong` was listed here until FDW-8303 gave every description one limit, checked in one place. Nothing
returns it, so it is gone.
