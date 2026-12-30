Compared 8d3148a507 (1.8.0) with 8966b63169 (internal, 1.8.1): 351 breaking entries in 68 packages (11 type removed, 1 type moved, 1 type declaration changed, 1 base type or interface removed, 17 member removed, 317 member signature changed, 2 member changed, 1 parameter renamed); 368 1.8.0 declarations in those entries; 43 members kept beside a new overload (not breaks); 84 new abstract or interface members implementers must add (listed apart).

Method: every .cs file under src/ of both commits parsed; every public type, every public member, every protected member of an unsealed type, every interface member compared by name + parameter types; was = the 1.8.0 declaration, now = the 1.8.1 declaration. A member whose 1.8.0 form is still there beside a new overload is listed apart under "Kept". Members and types that are new in 1.8.1 are not breaks. Generated code (source generators) is not in this list.

## Count per package

| package | removed types | moved types | declaration changed | base removed | member removed | renamed | signature changed | member changed | parameter renamed | breaking entries | 1.8.0 declarations | kept |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| Fdw.Calculations.Endpoints | 0 | 0 | 0 | 0 | 0 | 0 | 1 | 0 | 0 | 1 | 1 | 0 |
| Fdw.Commands.Data.Abstractions | 0 | 0 | 0 | 0 | 0 | 0 | 4 | 0 | 0 | 4 | 4 | 0 |
| Fdw.Data.Abstractions | 0 | 0 | 0 | 0 | 0 | 0 | 11 | 0 | 0 | 11 | 11 | 1 |
| Fdw.Data.DataContainers.Abstractions | 0 | 0 | 0 | 0 | 0 | 0 | 2 | 0 | 0 | 2 | 2 | 0 |
| Fdw.Data.DataSets.Abstractions | 0 | 0 | 0 | 0 | 0 | 0 | 4 | 0 | 0 | 4 | 4 | 0 |
| Fdw.Data.Http | 0 | 0 | 0 | 0 | 0 | 0 | 2 | 0 | 0 | 2 | 2 | 0 |
| Fdw.Data.Importers.Abstractions | 0 | 0 | 0 | 0 | 0 | 0 | 1 | 0 | 0 | 1 | 1 | 0 |
| Fdw.Data.MsSql | 0 | 0 | 0 | 0 | 0 | 0 | 15 | 0 | 0 | 15 | 18 | 0 |
| Fdw.Data.OData | 0 | 0 | 0 | 0 | 0 | 0 | 4 | 0 | 0 | 4 | 4 | 0 |
| Fdw.Data.PostgreSql | 0 | 0 | 0 | 0 | 0 | 0 | 9 | 0 | 0 | 9 | 12 | 0 |
| Fdw.Data.Sqlite | 0 | 0 | 0 | 0 | 0 | 0 | 8 | 0 | 0 | 8 | 11 | 0 |
| Fdw.Data.Transformations | 0 | 0 | 0 | 0 | 0 | 0 | 3 | 0 | 0 | 3 | 3 | 0 |
| Fdw.Documents.Abstractions | 0 | 0 | 0 | 0 | 0 | 0 | 2 | 0 | 0 | 2 | 2 | 0 |
| Fdw.Documents.Records.Abstractions | 0 | 0 | 0 | 0 | 1 | 0 | 5 | 1 | 0 | 7 | 7 | 0 |
| Fdw.Operations | 0 | 0 | 0 | 0 | 0 | 0 | 5 | 0 | 0 | 5 | 5 | 0 |
| Fdw.Operations.Abstractions | 0 | 0 | 0 | 0 | 0 | 0 | 10 | 0 | 0 | 10 | 10 | 0 |
| Fdw.Operations.Endpoints | 0 | 0 | 0 | 0 | 0 | 0 | 4 | 0 | 0 | 4 | 4 | 0 |
| Fdw.Orchestration.Abstractions | 0 | 0 | 0 | 0 | 0 | 0 | 2 | 0 | 0 | 2 | 2 | 0 |
| Fdw.Orchestration.Pipelines | 0 | 0 | 0 | 0 | 0 | 0 | 8 | 0 | 0 | 8 | 8 | 0 |
| Fdw.Schema.Abstractions | 0 | 0 | 0 | 0 | 0 | 0 | 5 | 0 | 0 | 5 | 5 | 0 |
| Fdw.Schema.Ddl | 0 | 0 | 0 | 0 | 0 | 0 | 1 | 0 | 0 | 1 | 1 | 0 |
| Fdw.Schema.Ddl.MsSql | 0 | 0 | 0 | 0 | 0 | 0 | 4 | 0 | 0 | 4 | 4 | 0 |
| Fdw.Security.Encryption | 0 | 0 | 0 | 0 | 0 | 0 | 1 | 0 | 0 | 1 | 1 | 0 |
| Fdw.Services | 0 | 0 | 0 | 0 | 0 | 0 | 7 | 0 | 0 | 7 | 7 | 0 |
| Fdw.Services.Abstractions | 0 | 0 | 0 | 0 | 1 | 0 | 0 | 0 | 0 | 1 | 1 | 0 |
| Fdw.Services.Agents | 0 | 0 | 0 | 0 | 0 | 0 | 1 | 0 | 0 | 1 | 1 | 0 |
| Fdw.Services.Calculations.Abstractions | 0 | 0 | 0 | 0 | 0 | 0 | 13 | 0 | 0 | 13 | 16 | 0 |
| Fdw.Services.Connections | 0 | 0 | 0 | 0 | 0 | 0 | 9 | 0 | 0 | 9 | 9 | 1 |
| Fdw.Services.Connections.Abstractions | 0 | 0 | 0 | 0 | 0 | 0 | 5 | 0 | 0 | 5 | 5 | 0 |
| Fdw.Services.Connections.Endpoints | 0 | 1 | 0 | 0 | 0 | 0 | 2 | 0 | 0 | 3 | 3 | 1 |
| Fdw.Services.Connections.Http | 0 | 0 | 0 | 0 | 0 | 0 | 3 | 0 | 0 | 3 | 3 | 0 |
| Fdw.Services.Connections.Http.Abstractions | 0 | 0 | 0 | 0 | 0 | 0 | 2 | 0 | 0 | 2 | 2 | 0 |
| Fdw.Services.Connections.MsSql | 0 | 0 | 0 | 0 | 0 | 0 | 15 | 0 | 0 | 15 | 15 | 0 |
| Fdw.Services.Connections.PostgreSql | 0 | 0 | 0 | 0 | 0 | 0 | 8 | 0 | 0 | 8 | 8 | 0 |
| Fdw.Services.Connections.RoslynWorkspace.Registration | 0 | 0 | 0 | 0 | 0 | 0 | 1 | 0 | 0 | 1 | 1 | 0 |
| Fdw.Services.Connections.Sql | 0 | 0 | 0 | 0 | 0 | 0 | 9 | 0 | 0 | 9 | 10 | 0 |
| Fdw.Services.Connections.Sqlite | 0 | 0 | 0 | 0 | 0 | 0 | 6 | 0 | 0 | 6 | 6 | 0 |
| Fdw.Services.Data | 0 | 0 | 0 | 0 | 0 | 0 | 17 | 1 | 1 | 19 | 19 | 2 |
| Fdw.Services.Data.Endpoints | 0 | 0 | 0 | 0 | 0 | 0 | 26 | 0 | 0 | 26 | 26 | 0 |
| Fdw.Services.Descriptions | 0 | 0 | 0 | 0 | 0 | 0 | 4 | 0 | 0 | 4 | 4 | 0 |
| Fdw.Services.Descriptions.Abstractions | 0 | 0 | 0 | 0 | 0 | 0 | 1 | 0 | 0 | 1 | 1 | 0 |
| Fdw.Services.Etl | 5 | 0 | 0 | 0 | 7 | 0 | 7 | 0 | 0 | 19 | 19 | 9 |
| Fdw.Services.Etl.Abstractions | 1 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 1 | 1 | 0 |
| Fdw.Services.ExternalIdentityProviders | 0 | 0 | 0 | 0 | 0 | 0 | 1 | 0 | 0 | 1 | 1 | 0 |
| Fdw.Services.Identity | 0 | 0 | 0 | 0 | 0 | 0 | 2 | 0 | 0 | 2 | 2 | 0 |
| Fdw.Services.Identity.Abstractions | 0 | 0 | 0 | 0 | 0 | 0 | 2 | 0 | 0 | 2 | 2 | 0 |
| Fdw.Services.Identity.ClientCredentials | 0 | 0 | 0 | 0 | 0 | 0 | 2 | 0 | 0 | 2 | 2 | 0 |
| Fdw.Services.Identity.Endpoints | 0 | 0 | 1 | 0 | 0 | 0 | 0 | 0 | 0 | 1 | 1 | 0 |
| Fdw.Services.Identity.JwtAssertion | 0 | 0 | 0 | 0 | 0 | 0 | 1 | 0 | 0 | 1 | 1 | 0 |
| Fdw.Services.Messaging | 0 | 0 | 0 | 0 | 0 | 0 | 2 | 0 | 0 | 2 | 2 | 0 |
| Fdw.Services.Multitenancy.Abstractions | 0 | 0 | 0 | 0 | 0 | 0 | 2 | 0 | 0 | 2 | 2 | 0 |
| Fdw.Services.Notifications.Abstractions | 0 | 0 | 0 | 0 | 0 | 0 | 16 | 0 | 0 | 16 | 16 | 0 |
| Fdw.Services.Pipelines.Endpoints | 0 | 0 | 0 | 0 | 0 | 0 | 17 | 0 | 0 | 17 | 21 | 3 |
| Fdw.Services.Quality | 0 | 0 | 0 | 0 | 0 | 0 | 1 | 0 | 0 | 1 | 1 | 0 |
| Fdw.Services.Scheduling.Abstractions | 0 | 0 | 0 | 0 | 0 | 0 | 6 | 0 | 0 | 6 | 6 | 0 |
| Fdw.Services.Scheduling.Endpoints | 0 | 0 | 0 | 0 | 0 | 0 | 1 | 0 | 0 | 1 | 1 | 0 |
| Fdw.Services.SecretManagers | 0 | 0 | 0 | 0 | 0 | 0 | 2 | 0 | 0 | 2 | 2 | 0 |
| Fdw.Services.SecretManagers.Abstractions | 0 | 0 | 0 | 0 | 0 | 0 | 2 | 0 | 0 | 2 | 2 | 0 |
| Fdw.Services.Settings | 0 | 0 | 0 | 0 | 0 | 0 | 3 | 0 | 0 | 3 | 3 | 7 |
| Fdw.Services.Users.Endpoints | 0 | 0 | 0 | 0 | 0 | 0 | 1 | 0 | 0 | 1 | 1 | 0 |
| Fdw.Services.Workspaces | 5 | 0 | 0 | 0 | 2 | 0 | 0 | 0 | 0 | 7 | 7 | 0 |
| Fdw.Services.Workspaces.Endpoints | 0 | 0 | 0 | 1 | 4 | 0 | 2 | 0 | 0 | 7 | 7 | 2 |
| Fdw.Sql.Commands.Abstractions | 0 | 0 | 0 | 0 | 0 | 0 | 3 | 0 | 0 | 3 | 3 | 0 |
| Fdw.Sql.Workspace | 0 | 0 | 0 | 0 | 1 | 0 | 0 | 0 | 0 | 1 | 1 | 0 |
| Fdw.Web.Analytics.Clients | 0 | 0 | 0 | 0 | 0 | 0 | 1 | 0 | 0 | 1 | 1 | 0 |
| Fdw.Web.RestEndpoints | 0 | 0 | 0 | 0 | 0 | 0 | 1 | 0 | 0 | 1 | 1 | 5 |
| Fdw.WebMcp.Hosting | 0 | 0 | 0 | 0 | 0 | 0 | 1 | 0 | 0 | 1 | 1 | 0 |
| Fdw.Workspace.Roslyn | 0 | 0 | 0 | 0 | 1 | 0 | 1 | 0 | 0 | 2 | 2 | 0 |

## Fdw.Calculations.Endpoints

### Member signature changed (1)

**WindowedCalculationEndpointBase** (`Fdw.Calculations.Endpoints`)
- was: `IGenericResult<IReadOnlyDictionary<string, object?>> ContextParameters(WindowedCalculationSpec spec)`
- now: `Task<IGenericResult<IReadOnlyDictionary<string, object?>>> ContextParameters(WindowedCalculationSpec spec, CancellationToken cancellationToken = default)`

## Fdw.Commands.Data.Abstractions

### Member signature changed (4)

**DataCommandTranslatorBase`1** (`Fdw.Commands.Data.Abstractions`)
- was: `abstract Task<IGenericResult<TCommand>> Translate(IDataCommand command, IStorageContainer container, CancellationToken cancellationToken = default)`
- now: `abstract Task<IGenericResult<TCommand>> Translate(IDataCommand command, IStorageContainer container, ILogger logger, CancellationToken cancellationToken = default)`
**IDataCommandTranslator`1** (`Fdw.Commands.Data.Abstractions`)
- was: `Task<IGenericResult<TCommand>> Translate(IDataCommand command, IStorageContainer container, CancellationToken cancellationToken = default)`
- now: `Task<IGenericResult<TCommand>> Translate(IDataCommand command, IStorageContainer container, ILogger logger, CancellationToken cancellationToken = default)`
**IVectorizedDataCommandTranslator`1** (`Fdw.Commands.Data.Abstractions`)
- was: `Task<IGenericResult<TCommand>> Translate(IVectorizedDataCommand command, IStorageContainer container, CancellationToken cancellationToken = default)`
- now: `Task<IGenericResult<TCommand>> Translate(IVectorizedDataCommand command, IStorageContainer container, ILogger logger, CancellationToken cancellationToken = default)`
**VectorizedDataCommandTranslatorBase`1** (`Fdw.Commands.Data.Abstractions`)
- was: `abstract Task<IGenericResult<TCommand>> Translate(IVectorizedDataCommand command, IStorageContainer container, CancellationToken cancellationToken = default)`
- now: `abstract Task<IGenericResult<TCommand>> Translate(IVectorizedDataCommand command, IStorageContainer container, ILogger logger, CancellationToken cancellationToken = default)`

## Fdw.Data.Abstractions

### Member signature changed (11)

**DataTypeBase** (`Fdw.Data.Abstractions`)
- was: `IGenericResult<object> Convert(object? value)`
- now: `IGenericResult<object> Convert(object? value, ILogger logger)`
**IContainerSchema** (`Fdw.Data.Abstractions`)
- was: `IReadOnlyList<IField> GetReturnedFields(bool includeMetadata, bool includeDescriptions, bool includeKeys)`
- now: `IReadOnlyList<IField> GetReturnedFields(bool includeMetadata, bool includeDescriptions, bool includeKeys, bool includePrivileged)`
**IDataType** (`Fdw.Data.Abstractions`)
- was: `IGenericResult<object> Convert(object? value)`
- now: `IGenericResult<object> Convert(object? value, ILogger logger)`
**ISchemaField** (`Fdw.Data.Abstractions`)
- was: `IGenericResult ValidateValue(object? value)`
- now: `IGenericResult ValidateValue(object? value, ILogger logger)`
**ISchemaField** (`Fdw.Data.Abstractions`)
- was: `IGenericResult<object?> ConvertValue(object? value)`
- now: `IGenericResult<object?> ConvertValue(object? value, ILogger logger)`
**IPocoMapper** (`Fdw.Data.Abstractions.Mappers.PocoMappers`)
- was: `IGenericResult<object> MapFromDictionary(IDictionary<string, object?> data)`
- now: `IGenericResult<object> MapFromDictionary(IDictionary<string, object?> data, ILogger logger)`
**IPocoMapper** (`Fdw.Data.Abstractions.Mappers.PocoMappers`)
- was: `IGenericResult<object> MapFromReader(DbDataReader reader, IStorageContainer container)`
- now: `IGenericResult<object> MapFromReader(DbDataReader reader, IStorageContainer container, ILogger logger)`
**PocoMapperBase** (`Fdw.Data.Abstractions.Mappers.PocoMappers`)
- was: `abstract IGenericResult<object> MapFromDictionary(IDictionary<string, object?> data)`
- now: `abstract IGenericResult<object> MapFromDictionary(IDictionary<string, object?> data, ILogger logger)`
**PocoMapperBase** (`Fdw.Data.Abstractions.Mappers.PocoMappers`)
- was: `abstract IGenericResult<object> MapFromReader(DbDataReader reader, IStorageContainer container)`
- now: `abstract IGenericResult<object> MapFromReader(DbDataReader reader, IStorageContainer container, ILogger logger)`
**DataLocation** (`Fdw.Data.DataStores.Abstractions`)
- was: `static IGenericResult<DataLocation> Parse(string canonicalString)`
- now: `static IGenericResult<DataLocation> Parse(string canonicalString, ILogger logger)`
**IDataPath** (`Fdw.Data.DataStores.Abstractions`)
- was: `IGenericResult ValidateParameters(IDictionary<string, object> parameters)`
- now: `IGenericResult ValidateParameters(IDictionary<string, object> parameters, ILogger logger)`

## Fdw.Data.DataContainers.Abstractions

### Member signature changed (2)

**SchemaField** (`Fdw.Data.DataContainers.Abstractions`)
- was: `IGenericResult ValidateValue(object? value)`
- now: `IGenericResult ValidateValue(object? value, ILogger logger)`
**SchemaField** (`Fdw.Data.DataContainers.Abstractions`)
- was: `IGenericResult<object?> ConvertValue(object? value)`
- now: `IGenericResult<object?> ConvertValue(object? value, ILogger logger)`

## Fdw.Data.DataSets.Abstractions

### Member signature changed (4)

**DataSetTypeBase** (`Fdw.Data.DataSets.Abstractions`)
- was: `abstract IGenericResult<DataSetReach> Reads(IGenericConfiguration dataSet)`
- now: `abstract IGenericResult<DataSetReach> Reads(IGenericConfiguration dataSet, ILogger logger)`
**DataSetTypeBase** (`Fdw.Data.DataSets.Abstractions`)
- was: `abstract IGenericResult<DataSetReach> Writes(IGenericConfiguration dataSet)`
- now: `abstract IGenericResult<DataSetReach> Writes(IGenericConfiguration dataSet, ILogger logger)`
**IDataSetType** (`Fdw.Data.DataSets.Abstractions`)
- was: `IGenericResult<DataSetReach> Reads(IGenericConfiguration dataSet)`
- now: `IGenericResult<DataSetReach> Reads(IGenericConfiguration dataSet, ILogger logger)`
**IDataSetType** (`Fdw.Data.DataSets.Abstractions`)
- was: `IGenericResult<DataSetReach> Writes(IGenericConfiguration dataSet)`
- now: `IGenericResult<DataSetReach> Writes(IGenericConfiguration dataSet, ILogger logger)`

## Fdw.Data.Http

### Member signature changed (2)

**EndpointContainer** (`Fdw.Data.Http.Containers`)
- was: `static IGenericResult<EndpointContainer> Create(string name, HttpPath path, IContainerSchema schema, IFormatType format, string[] httpMethods, string? recordSelector = null, bool flattenNestedObjects = false, string flattenSeparator = ".")`
- now: `static IGenericResult<EndpointContainer> Create(string name, HttpPath path, IContainerSchema schema, IFormatType format, string[] httpMethods, ILogger logger, string? recordSelector = null, bool flattenNestedObjects = false, string flattenSeparator = ".")`
**RestQueryTranslator** (`Fdw.Data.Http`)
- was: `Task<IGenericResult<HttpRequestMessage>> Translate(IDataCommand command, IStorageContainer container, CancellationToken cancellationToken = default)`
- now: `Task<IGenericResult<HttpRequestMessage>> Translate(IDataCommand command, IStorageContainer container, ILogger logger, CancellationToken cancellationToken = default)`

## Fdw.Data.Importers.Abstractions

### Member signature changed (1)

**SchemaImporterBase`1** (`Fdw.Data.SchemaImporters.Abstractions`)
- was: `SchemaImporterBase(string name, string description, string dataStoreType)`
- now: `SchemaImporterBase(string name, string description, string dataStoreType, ILogger? logger = null)`

## Fdw.Data.MsSql

### Member signature changed (15)

**IMsSqlStagingTranslator** (`Fdw.Data.MsSql`)
- was: `IGenericResult<MsSqlStagedWrite> Stage(IDataCommand command, IStorageContainer container)`
- now: `IGenericResult<MsSqlStagedWrite> Stage(IDataCommand command, IStorageContainer container, ILogger logger)`
**MsSqlDeleteTranslator** (`Fdw.Data.MsSql`)
- was: `override Task<IGenericResult<SqlCommand>> Translate(IDataCommand command, IStorageContainer container, CancellationToken cancellationToken = default)`
- was: `Task<IGenericResult<SqlCommand>> Translate(IFilterableCommand command, IStorageContainer container, CancellationToken cancellationToken = default)`
- now: `override Task<IGenericResult<SqlCommand>> Translate(IDataCommand command, IStorageContainer container, ILogger logger, CancellationToken cancellationToken = default)`
- now: `Task<IGenericResult<SqlCommand>> Translate(IFilterableCommand command, IStorageContainer container, ILogger logger, CancellationToken cancellationToken = default)`
**MsSqlFindTranslator** (`Fdw.Data.MsSql`)
- was: `override Task<IGenericResult<SqlCommand>> Translate(IDataCommand command, IStorageContainer container, CancellationToken cancellationToken = default)`
- now: `override Task<IGenericResult<SqlCommand>> Translate(IDataCommand command, IStorageContainer container, ILogger logger, CancellationToken cancellationToken = default)`
**MsSqlInsertTranslator** (`Fdw.Data.MsSql`)
- was: `override Task<IGenericResult<SqlCommand>> Translate(IDataCommand command, IStorageContainer container, CancellationToken cancellationToken = default)`
- now: `override Task<IGenericResult<SqlCommand>> Translate(IDataCommand command, IStorageContainer container, ILogger logger, CancellationToken cancellationToken = default)`
**MsSqlInsertTranslator** (`Fdw.Data.MsSql`)
- was: `static IGenericResult<MsSqlBulkCopyPlan> Plan(IDataCommand command, IStorageContainer container)`
- now: `static IGenericResult<MsSqlBulkCopyPlan> Plan(IDataCommand command, IStorageContainer container, ILogger logger)`
**MsSqlNearestTranslator** (`Fdw.Data.MsSql`)
- was: `override Task<IGenericResult<SqlCommand>> Translate(IVectorizedDataCommand command, IStorageContainer container, CancellationToken cancellationToken = default)`
- now: `override Task<IGenericResult<SqlCommand>> Translate(IVectorizedDataCommand command, IStorageContainer container, ILogger logger, CancellationToken cancellationToken = default)`
**MsSqlQueryTranslator** (`Fdw.Data.MsSql`)
- was: `override Task<IGenericResult<SqlCommand>> Translate(IDataCommand command, IStorageContainer container, CancellationToken cancellationToken = default)`
- was: `Task<IGenericResult<SqlCommand>> Translate(IQueryCommand command, IStorageContainer container, CancellationToken cancellationToken = default)`
- now: `override Task<IGenericResult<SqlCommand>> Translate(IDataCommand command, IStorageContainer container, ILogger logger, CancellationToken cancellationToken = default)`
- now: `Task<IGenericResult<SqlCommand>> Translate(IQueryCommand command, IStorageContainer container, ILogger logger, CancellationToken cancellationToken = default)`
**MsSqlUpdateTranslator** (`Fdw.Data.MsSql`)
- was: `override Task<IGenericResult<SqlCommand>> Translate(IDataCommand command, IStorageContainer container, CancellationToken cancellationToken = default)`
- was: `Task<IGenericResult<SqlCommand>> Translate(IFilterableCommand command, IStorageContainer container, CancellationToken cancellationToken = default)`
- now: `override Task<IGenericResult<SqlCommand>> Translate(IDataCommand command, IStorageContainer container, ILogger logger, CancellationToken cancellationToken = default)`
- now: `Task<IGenericResult<SqlCommand>> Translate(IFilterableCommand command, IStorageContainer container, ILogger logger, CancellationToken cancellationToken = default)`
**MsSqlBulkDeleteTranslator** (`Fdw.Data.MsSql.Translators`)
- was: `IGenericResult<MsSqlStagedWrite> Stage(IDataCommand command, IStorageContainer container)`
- now: `IGenericResult<MsSqlStagedWrite> Stage(IDataCommand command, IStorageContainer container, ILogger logger)`
**MsSqlBulkDeleteTranslator** (`Fdw.Data.MsSql.Translators`)
- was: `override Task<IGenericResult<SqlCommand>> Translate(IDataCommand command, IStorageContainer container, CancellationToken cancellationToken = default)`
- now: `override Task<IGenericResult<SqlCommand>> Translate(IDataCommand command, IStorageContainer container, ILogger logger, CancellationToken cancellationToken = default)`
**MsSqlBulkUpdateTranslator** (`Fdw.Data.MsSql.Translators`)
- was: `IGenericResult<MsSqlStagedWrite> Stage(IDataCommand command, IStorageContainer container)`
- now: `IGenericResult<MsSqlStagedWrite> Stage(IDataCommand command, IStorageContainer container, ILogger logger)`
**MsSqlBulkUpdateTranslator** (`Fdw.Data.MsSql.Translators`)
- was: `override Task<IGenericResult<SqlCommand>> Translate(IDataCommand command, IStorageContainer container, CancellationToken cancellationToken = default)`
- now: `override Task<IGenericResult<SqlCommand>> Translate(IDataCommand command, IStorageContainer container, ILogger logger, CancellationToken cancellationToken = default)`
**MsSqlProcedureTranslator** (`Fdw.Data.MsSql.Translators`)
- was: `override Task<IGenericResult<SqlCommand>> Translate(IDataCommand command, IStorageContainer container, CancellationToken cancellationToken = default)`
- now: `override Task<IGenericResult<SqlCommand>> Translate(IDataCommand command, IStorageContainer container, ILogger logger, CancellationToken cancellationToken = default)`
**MsSqlUpsertTranslatorBase** (`Fdw.Data.MsSql.Translators`)
- was: `IGenericResult<MsSqlStagedWrite> Stage(IDataCommand command, IStorageContainer container)`
- now: `IGenericResult<MsSqlStagedWrite> Stage(IDataCommand command, IStorageContainer container, ILogger logger)`
**MsSqlUpsertTranslatorBase** (`Fdw.Data.MsSql.Translators`)
- was: `override Task<IGenericResult<SqlCommand>> Translate(IDataCommand command, IStorageContainer container, CancellationToken cancellationToken = default)`
- now: `override Task<IGenericResult<SqlCommand>> Translate(IDataCommand command, IStorageContainer container, ILogger logger, CancellationToken cancellationToken = default)`

## Fdw.Data.OData

### Member signature changed (4)

**ODataDeleteTranslator** (`Fdw.Data.OData`)
- was: `override Task<IGenericResult<HttpRequestMessage>> Translate(IDataCommand command, IStorageContainer container, CancellationToken cancellationToken = default)`
- now: `override Task<IGenericResult<HttpRequestMessage>> Translate(IDataCommand command, IStorageContainer container, ILogger logger, CancellationToken cancellationToken = default)`
**ODataInsertTranslator** (`Fdw.Data.OData`)
- was: `override Task<IGenericResult<HttpRequestMessage>> Translate(IDataCommand command, IStorageContainer container, CancellationToken cancellationToken = default)`
- now: `override Task<IGenericResult<HttpRequestMessage>> Translate(IDataCommand command, IStorageContainer container, ILogger logger, CancellationToken cancellationToken = default)`
**ODataQueryTranslator** (`Fdw.Data.OData`)
- was: `override Task<IGenericResult<HttpRequestMessage>> Translate(IDataCommand command, IStorageContainer container, CancellationToken cancellationToken = default)`
- now: `override Task<IGenericResult<HttpRequestMessage>> Translate(IDataCommand command, IStorageContainer container, ILogger logger, CancellationToken cancellationToken = default)`
**ODataUpdateTranslator** (`Fdw.Data.OData`)
- was: `override Task<IGenericResult<HttpRequestMessage>> Translate(IDataCommand command, IStorageContainer container, CancellationToken cancellationToken = default)`
- now: `override Task<IGenericResult<HttpRequestMessage>> Translate(IDataCommand command, IStorageContainer container, ILogger logger, CancellationToken cancellationToken = default)`

## Fdw.Data.PostgreSql

### Member signature changed (9)

**PostgreSqlBulkDeleteTranslator** (`Fdw.Data.PostgreSql`)
- was: `override Task<IGenericResult<NpgsqlCommand>> Translate(IDataCommand command, IStorageContainer container, CancellationToken cancellationToken = default)`
- now: `override Task<IGenericResult<NpgsqlCommand>> Translate(IDataCommand command, IStorageContainer container, ILogger logger, CancellationToken cancellationToken = default)`
**PostgreSqlBulkUpdateTranslator** (`Fdw.Data.PostgreSql`)
- was: `override Task<IGenericResult<NpgsqlCommand>> Translate(IDataCommand command, IStorageContainer container, CancellationToken cancellationToken = default)`
- now: `override Task<IGenericResult<NpgsqlCommand>> Translate(IDataCommand command, IStorageContainer container, ILogger logger, CancellationToken cancellationToken = default)`
**PostgreSqlDeleteTranslator** (`Fdw.Data.PostgreSql`)
- was: `override Task<IGenericResult<NpgsqlCommand>> Translate(IDataCommand command, IStorageContainer container, CancellationToken cancellationToken = default)`
- was: `Task<IGenericResult<NpgsqlCommand>> Translate(IFilterableCommand command, IStorageContainer container, CancellationToken cancellationToken = default)`
- now: `override Task<IGenericResult<NpgsqlCommand>> Translate(IDataCommand command, IStorageContainer container, ILogger logger, CancellationToken cancellationToken = default)`
- now: `Task<IGenericResult<NpgsqlCommand>> Translate(IFilterableCommand command, IStorageContainer container, ILogger logger, CancellationToken cancellationToken = default)`
**PostgreSqlFindTranslator** (`Fdw.Data.PostgreSql`)
- was: `override Task<IGenericResult<NpgsqlCommand>> Translate(IDataCommand command, IStorageContainer container, CancellationToken cancellationToken = default)`
- now: `override Task<IGenericResult<NpgsqlCommand>> Translate(IDataCommand command, IStorageContainer container, ILogger logger, CancellationToken cancellationToken = default)`
**PostgreSqlInsertTranslator** (`Fdw.Data.PostgreSql`)
- was: `override Task<IGenericResult<NpgsqlCommand>> Translate(IDataCommand command, IStorageContainer container, CancellationToken cancellationToken = default)`
- now: `override Task<IGenericResult<NpgsqlCommand>> Translate(IDataCommand command, IStorageContainer container, ILogger logger, CancellationToken cancellationToken = default)`
**PostgreSqlInsertTranslator** (`Fdw.Data.PostgreSql`)
- was: `static IGenericResult<PostgreSqlBulkCopyPlan> Plan(IDataCommand command, IStorageContainer container)`
- now: `static IGenericResult<PostgreSqlBulkCopyPlan> Plan(IDataCommand command, IStorageContainer container, ILogger logger)`
**PostgreSqlQueryTranslator** (`Fdw.Data.PostgreSql`)
- was: `override Task<IGenericResult<NpgsqlCommand>> Translate(IDataCommand command, IStorageContainer container, CancellationToken cancellationToken = default)`
- was: `Task<IGenericResult<NpgsqlCommand>> Translate(IQueryCommand command, IStorageContainer container, CancellationToken cancellationToken = default)`
- now: `override Task<IGenericResult<NpgsqlCommand>> Translate(IDataCommand command, IStorageContainer container, ILogger logger, CancellationToken cancellationToken = default)`
- now: `Task<IGenericResult<NpgsqlCommand>> Translate(IQueryCommand command, IStorageContainer container, ILogger logger, CancellationToken cancellationToken = default)`
**PostgreSqlUpdateTranslator** (`Fdw.Data.PostgreSql`)
- was: `override Task<IGenericResult<NpgsqlCommand>> Translate(IDataCommand command, IStorageContainer container, CancellationToken cancellationToken = default)`
- was: `Task<IGenericResult<NpgsqlCommand>> Translate(IFilterableCommand command, IStorageContainer container, CancellationToken cancellationToken = default)`
- now: `override Task<IGenericResult<NpgsqlCommand>> Translate(IDataCommand command, IStorageContainer container, ILogger logger, CancellationToken cancellationToken = default)`
- now: `Task<IGenericResult<NpgsqlCommand>> Translate(IFilterableCommand command, IStorageContainer container, ILogger logger, CancellationToken cancellationToken = default)`
**PostgreSqlUpsertTranslatorBase** (`Fdw.Data.PostgreSql.Translators`)
- was: `override Task<IGenericResult<NpgsqlCommand>> Translate(IDataCommand command, IStorageContainer container, CancellationToken cancellationToken = default)`
- now: `override Task<IGenericResult<NpgsqlCommand>> Translate(IDataCommand command, IStorageContainer container, ILogger logger, CancellationToken cancellationToken = default)`

## Fdw.Data.Sqlite

### Member signature changed (8)

**SqliteUpsertTranslatorBase** (`Fdw.Data.Sqlite.Translators`)
- was: `override Task<IGenericResult<SqliteCommand>> Translate(IDataCommand command, IStorageContainer container, CancellationToken cancellationToken = default)`
- now: `override Task<IGenericResult<SqliteCommand>> Translate(IDataCommand command, IStorageContainer container, ILogger logger, CancellationToken cancellationToken = default)`
**SqliteBulkDeleteTranslator** (`Fdw.Services.Connections.Sqlite`)
- was: `override Task<IGenericResult<SqliteCommand>> Translate(IDataCommand command, IStorageContainer container, CancellationToken cancellationToken = default)`
- now: `override Task<IGenericResult<SqliteCommand>> Translate(IDataCommand command, IStorageContainer container, ILogger logger, CancellationToken cancellationToken = default)`
**SqliteBulkUpdateTranslator** (`Fdw.Services.Connections.Sqlite`)
- was: `override Task<IGenericResult<SqliteCommand>> Translate(IDataCommand command, IStorageContainer container, CancellationToken cancellationToken = default)`
- now: `override Task<IGenericResult<SqliteCommand>> Translate(IDataCommand command, IStorageContainer container, ILogger logger, CancellationToken cancellationToken = default)`
**SqliteDeleteTranslator** (`Fdw.Services.Connections.Sqlite`)
- was: `override Task<IGenericResult<SqliteCommand>> Translate(IDataCommand command, IStorageContainer container, CancellationToken cancellationToken = default)`
- was: `Task<IGenericResult<SqliteCommand>> Translate(IFilterableCommand command, IStorageContainer container, CancellationToken cancellationToken = default)`
- now: `override Task<IGenericResult<SqliteCommand>> Translate(IDataCommand command, IStorageContainer container, ILogger logger, CancellationToken cancellationToken = default)`
- now: `Task<IGenericResult<SqliteCommand>> Translate(IFilterableCommand command, IStorageContainer container, ILogger logger, CancellationToken cancellationToken = default)`
**SqliteFindTranslator** (`Fdw.Services.Connections.Sqlite`)
- was: `override Task<IGenericResult<SqliteCommand>> Translate(IDataCommand command, IStorageContainer container, CancellationToken cancellationToken = default)`
- now: `override Task<IGenericResult<SqliteCommand>> Translate(IDataCommand command, IStorageContainer container, ILogger logger, CancellationToken cancellationToken = default)`
**SqliteInsertTranslator** (`Fdw.Services.Connections.Sqlite`)
- was: `override Task<IGenericResult<SqliteCommand>> Translate(IDataCommand command, IStorageContainer container, CancellationToken cancellationToken = default)`
- now: `override Task<IGenericResult<SqliteCommand>> Translate(IDataCommand command, IStorageContainer container, ILogger logger, CancellationToken cancellationToken = default)`
**SqliteQueryTranslator** (`Fdw.Services.Connections.Sqlite`)
- was: `override Task<IGenericResult<SqliteCommand>> Translate(IDataCommand command, IStorageContainer container, CancellationToken cancellationToken = default)`
- was: `Task<IGenericResult<SqliteCommand>> Translate(IQueryCommand command, IStorageContainer container, CancellationToken cancellationToken = default)`
- now: `override Task<IGenericResult<SqliteCommand>> Translate(IDataCommand command, IStorageContainer container, ILogger logger, CancellationToken cancellationToken = default)`
- now: `Task<IGenericResult<SqliteCommand>> Translate(IQueryCommand command, IStorageContainer container, ILogger logger, CancellationToken cancellationToken = default)`
**SqliteUpdateTranslator** (`Fdw.Services.Connections.Sqlite`)
- was: `override Task<IGenericResult<SqliteCommand>> Translate(IDataCommand command, IStorageContainer container, CancellationToken cancellationToken = default)`
- was: `Task<IGenericResult<SqliteCommand>> Translate(IFilterableCommand command, IStorageContainer container, CancellationToken cancellationToken = default)`
- now: `override Task<IGenericResult<SqliteCommand>> Translate(IDataCommand command, IStorageContainer container, ILogger logger, CancellationToken cancellationToken = default)`
- now: `Task<IGenericResult<SqliteCommand>> Translate(IFilterableCommand command, IStorageContainer container, ILogger logger, CancellationToken cancellationToken = default)`

## Fdw.Data.Transformations

### Member signature changed (3)

**BuiltTransformationConverter** (`Fdw.Data.Transformations`)
- was: `static IGenericResult<CalculationArrayDefinition> ToArray(BuiltTransformationConfiguration built, CalculationLimits limits)`
- now: `static IGenericResult<CalculationArrayDefinition> ToArray(BuiltTransformationConfiguration built, CalculationLimits limits, ILogger logger)`
**BuiltTransformationSetReader** (`Fdw.Data.Transformations`)
- was: `static IGenericResult<CalculationSetDefinition> ToDefinition(BuiltTransformationConfiguration built, CalculationLimits limits)`
- now: `static IGenericResult<CalculationSetDefinition> ToDefinition(BuiltTransformationConfiguration built, CalculationLimits limits, ILogger logger)`
**BuiltTransformationSetWriter** (`Fdw.Data.Transformations`)
- was: `static IGenericResult Apply(BuiltTransformationConfiguration built, CalculationSetDefinition definition)`
- now: `static IGenericResult Apply(BuiltTransformationConfiguration built, CalculationSetDefinition definition, ILogger logger)`

## Fdw.Documents.Abstractions

### Member signature changed (2)

**DocumentPath** (`Fdw.Documents.Abstractions`)
- was: `static IGenericResult<DocumentPath> Parse(string? text)`
- now: `static IGenericResult<DocumentPath> Parse(string? text, ILogger logger)`
**DocumentScope** (`Fdw.Documents.Abstractions`)
- was: `DocumentScope(DocumentPath root)`
- now: `DocumentScope(DocumentPath root, ILogger? logger = null)`

## Fdw.Documents.Records.Abstractions

### Member removed (1)

**IReminderEntry** (`Fdw.Documents.Records.Abstractions`)
- was: `string Recipient { get }`
- now: removed

### Member signature changed (5)

**ScopedDefinitions** (`Fdw.Documents.Records.Abstractions.Definitions`)
- was: `static IGenericResult MayDefine<T>(IReadOnlyList<T> rows, Guid? tenantId, Guid? organizationId, string code, bool locked) where T: IScopedDefinition`
- now: `static IGenericResult MayDefine<T>(IReadOnlyList<T> rows, Guid? tenantId, Guid? organizationId, string code, bool locked, ILogger logger) where T: IScopedDefinition`
**ScopedDefinitions** (`Fdw.Documents.Records.Abstractions.Definitions`)
- was: `static IGenericResult<EffectiveDefinition<T>> Effective<T>(IReadOnlyList<T> rows, Guid tenantId, Guid? organizationId, string code) where T: IScopedDefinition`
- now: `static IGenericResult<EffectiveDefinition<T>> Effective<T>(IReadOnlyList<T> rows, Guid tenantId, Guid? organizationId, string code, ILogger logger) where T: IScopedDefinition`
**ScopedDefinitions** (`Fdw.Documents.Records.Abstractions.Definitions`)
- was: `static IGenericResult<IReadOnlyList<EffectiveDefinition<T>>> All<T>(IReadOnlyList<T> rows, Guid tenantId, Guid? organizationId) where T: IScopedDefinition`
- now: `static IGenericResult<IReadOnlyList<EffectiveDefinition<T>>> All<T>(IReadOnlyList<T> rows, Guid tenantId, Guid? organizationId, ILogger logger) where T: IScopedDefinition`
**DocumentLinkRule** (`Fdw.Documents.Records.Abstractions.Links`)
- was: `static Task<IGenericResult> Check(IDocumentLink link, Guid tenantId, IReadOnlyList<ILinkKindDefinition> linkKinds, ILinkTargets targets, CancellationToken cancellationToken = default)`
- now: `static Task<IGenericResult> Check(IDocumentLink link, Guid tenantId, IReadOnlyList<ILinkKindDefinition> linkKinds, ILinkTargets targets, ILogger logger, CancellationToken cancellationToken = default)`
**PublicIds** (`Fdw.Documents.Records.Abstractions`)
- was: `static IGenericResult<Guid> Check(Guid id, string entity)`
- now: `static IGenericResult<Guid> Check(Guid id, string entity, ILogger logger)`

### Member changed (1)

**IReminderEntry** (`Fdw.Documents.Records.Abstractions`)
- was: `Guid RequirementId { get }`
- now: `Guid? RequirementId { get }`

## Fdw.Operations

### Member signature changed (5)

**EvaluationCriteriaReader** (`Fdw.Operations.Evaluations`)
- was: `static IGenericResult<IFilterNode> From(string evaluation, EvaluationRuleConfiguration rule)`
- now: `static IGenericResult<IFilterNode> From(string evaluation, EvaluationRuleConfiguration rule, ILogger logger)`
**EvaluationDefinitions** (`Fdw.Operations.Evaluations`)
- was: `static IGenericResult<Evaluation<TSubject, TPolicy>> As<TSubject, TPolicy>(IEvaluationDefinition definition, TSubject subject, TPolicy policy) where TSubject: IEvaluationSubjectKind where TPolicy: IResultPolicy`
- now: `static IGenericResult<Evaluation<TSubject, TPolicy>> As<TSubject, TPolicy>(IEvaluationDefinition definition, TSubject subject, TPolicy policy, ILogger logger) where TSubject: IEvaluationSubjectKind where TPolicy: IResultPolicy`
**EvaluationDefinitions** (`Fdw.Operations.Evaluations`)
- was: `static IGenericResult<IEvaluationDefinition> From(IEvaluationImplementationConfiguration stored)`
- now: `static IGenericResult<IEvaluationDefinition> From(IEvaluationImplementationConfiguration stored, ILogger logger)`
**EvaluationParameterReader** (`Fdw.Operations.Evaluations`)
- was: `static IGenericResult<IReadOnlyDictionary<string, object?>> From(IEvaluation type, string evaluation, IEnumerable<EvaluationParameterConfiguration> stored)`
- now: `static IGenericResult<IReadOnlyDictionary<string, object?>> From(IEvaluation type, string evaluation, IEnumerable<EvaluationParameterConfiguration> stored, ILogger logger)`
**EscalationService** (`Fdw.Operations`)
- was: `EscalationService(IEscalationConfigurationProvider provider, ILoggerFactory loggerFactory)`
- now: `EscalationService(IEscalationConfigurationProvider provider, IOutboundAddressPolicy outboundAddresses, IRecipientDomainPolicy recipientDomains, ILoggerFactory loggerFactory)` (FDW-9245)

## Fdw.Operations.Abstractions

### Member signature changed (10)

**AlertResultPolicy** (`Fdw.Operations.Abstractions.Evaluations`)
- was: `override Task<IGenericResult> Handle(EscalationFiring firing, IServiceProvider services, CancellationToken cancellationToken = default)`
- now: `override Task<IGenericResult> Handle(EscalationFiring firing, IServiceProvider services, ILogger logger, CancellationToken cancellationToken = default)`
**ContinueResultPolicy** (`Fdw.Operations.Abstractions.Evaluations`)
- was: `override Task<IGenericResult> Handle(EscalationFiring firing, IServiceProvider services, CancellationToken cancellationToken = default)`
- now: `override Task<IGenericResult> Handle(EscalationFiring firing, IServiceProvider services, ILogger logger, CancellationToken cancellationToken = default)`
**DisableConnectionResultPolicy** (`Fdw.Operations.Abstractions.Evaluations`)
- was: `override Task<IGenericResult> Handle(EscalationFiring firing, IServiceProvider services, CancellationToken cancellationToken = default)`
- now: `override Task<IGenericResult> Handle(EscalationFiring firing, IServiceProvider services, ILogger logger, CancellationToken cancellationToken = default)`
**DisablePipelineResultPolicy** (`Fdw.Operations.Abstractions.Evaluations`)
- was: `override Task<IGenericResult> Handle(EscalationFiring firing, IServiceProvider services, CancellationToken cancellationToken = default)`
- now: `override Task<IGenericResult> Handle(EscalationFiring firing, IServiceProvider services, ILogger logger, CancellationToken cancellationToken = default)`
**HoldNewRunsResultPolicy** (`Fdw.Operations.Abstractions.Evaluations`)
- was: `override Task<IGenericResult> Handle(EscalationFiring firing, IServiceProvider services, CancellationToken cancellationToken = default)`
- now: `override Task<IGenericResult> Handle(EscalationFiring firing, IServiceProvider services, ILogger logger, CancellationToken cancellationToken = default)`
**IResultPolicy** (`Fdw.Operations.Abstractions.Evaluations`)
- was: `Task<IGenericResult> Handle(EscalationFiring firing, IServiceProvider services, CancellationToken cancellationToken = default)`
- now: `Task<IGenericResult> Handle(EscalationFiring firing, IServiceProvider services, ILogger logger, CancellationToken cancellationToken = default)`
**NotifyResultPolicy** (`Fdw.Operations.Abstractions.Evaluations`)
- was: `override Task<IGenericResult> Handle(EscalationFiring firing, IServiceProvider services, CancellationToken cancellationToken = default)`
- now: `override Task<IGenericResult> Handle(EscalationFiring firing, IServiceProvider services, ILogger logger, CancellationToken cancellationToken = default)`
**PauseScheduleResultPolicy** (`Fdw.Operations.Abstractions.Evaluations`)
- was: `override Task<IGenericResult> Handle(EscalationFiring firing, IServiceProvider services, CancellationToken cancellationToken = default)`
- now: `override Task<IGenericResult> Handle(EscalationFiring firing, IServiceProvider services, ILogger logger, CancellationToken cancellationToken = default)`
**ResultPolicyBase** (`Fdw.Operations.Abstractions.Evaluations`)
- was: `abstract Task<IGenericResult> Handle(EscalationFiring firing, IServiceProvider services, CancellationToken cancellationToken = default)`
- now: `abstract Task<IGenericResult> Handle(EscalationFiring firing, IServiceProvider services, ILogger logger, CancellationToken cancellationToken = default)`
**StopRunResultPolicy** (`Fdw.Operations.Abstractions.Evaluations`)
- was: `override Task<IGenericResult> Handle(EscalationFiring firing, IServiceProvider services, CancellationToken cancellationToken = default)`
- now: `override Task<IGenericResult> Handle(EscalationFiring firing, IServiceProvider services, ILogger logger, CancellationToken cancellationToken = default)`

## Fdw.Operations.Endpoints

### Member signature changed (4)

**EvaluationMapper** (`Fdw.Operations.Endpoints.Evaluations`)
- was: `static IGenericResult<EvaluationImplementationConfiguration> ToConfiguration(EvaluationPayload payload, Guid id)`
- now: `static IGenericResult<EvaluationImplementationConfiguration> ToConfiguration(EvaluationPayload payload, Guid id, ILogger logger)`
**EvaluationMapper** (`Fdw.Operations.Endpoints.Evaluations`)
- was: `static IGenericResult<EvaluationPayload> ToPayload(IEvaluationImplementationConfiguration stored)`
- now: `static IGenericResult<EvaluationPayload> ToPayload(IEvaluationImplementationConfiguration stored, ILogger logger)`
**EvaluationReads** (`Fdw.Operations.Endpoints.Evaluations`)
- was: `static Task<IGenericResult<EvaluationPayload?>> Find(IEvaluationConfigurationProvider evaluations, string name, CancellationToken ct)`
- now: `static Task<IGenericResult<EvaluationPayload?>> Find(IEvaluationConfigurationProvider evaluations, string name, ILogger logger, CancellationToken ct)`
**EvaluationRefusal** (`Fdw.Operations.Endpoints.Evaluations`)
- was: `static IGenericResult<TValue> Of<TValue>(string evaluation, string reason)`
- now: `static IGenericResult<TValue> Of<TValue>(string evaluation, string reason, ILogger logger)`

## Fdw.Orchestration.Abstractions

### Member signature changed (2)

**IValidationRuleType** (`Fdw.Orchestration.Pipelines.Abstractions.TypeCollections.ValidationRuleTypeOptions`)
- was: `Task<IGenericResult<ValidationRuleResult>> Validate(IReadOnlyDictionary<string, object?> record, IReadOnlyList<string> fields, IReadOnlyDictionary<string, object?> parameters, CancellationToken cancellationToken = default)`
- now: `Task<IGenericResult<ValidationRuleResult>> Validate(IReadOnlyDictionary<string, object?> record, IReadOnlyList<string> fields, IReadOnlyDictionary<string, object?> parameters, ILogger logger, CancellationToken cancellationToken = default)`
**ValidationRuleTypeBase** (`Fdw.Orchestration.Pipelines.Abstractions.TypeCollections.ValidationRuleTypeOptions`)
- was: `abstract Task<IGenericResult<ValidationRuleResult>> Validate(IReadOnlyDictionary<string, object?> record, IReadOnlyList<string> fields, IReadOnlyDictionary<string, object?> parameters, CancellationToken cancellationToken = default)`
- now: `abstract Task<IGenericResult<ValidationRuleResult>> Validate(IReadOnlyDictionary<string, object?> record, IReadOnlyList<string> fields, IReadOnlyDictionary<string, object?> parameters, ILogger logger, CancellationToken cancellationToken = default)`

## Fdw.Orchestration.Pipelines

### Member signature changed (8)

**CustomValidationRuleType** (`Fdw.Orchestration.Pipelines.TypeCollections.ValidationRuleTypes`)
- was: `override Task<IGenericResult<ValidationRuleResult>> Validate(IReadOnlyDictionary<string, object?> record, IReadOnlyList<string> fields, IReadOnlyDictionary<string, object?> parameters, CancellationToken cancellationToken = default)`
- now: `override Task<IGenericResult<ValidationRuleResult>> Validate(IReadOnlyDictionary<string, object?> record, IReadOnlyList<string> fields, IReadOnlyDictionary<string, object?> parameters, ILogger logger, CancellationToken cancellationToken = default)`
**DataTypeValidationRuleType** (`Fdw.Orchestration.Pipelines.TypeCollections.ValidationRuleTypes`)
- was: `override Task<IGenericResult<ValidationRuleResult>> Validate(IReadOnlyDictionary<string, object?> record, IReadOnlyList<string> fields, IReadOnlyDictionary<string, object?> parameters, CancellationToken cancellationToken = default)`
- now: `override Task<IGenericResult<ValidationRuleResult>> Validate(IReadOnlyDictionary<string, object?> record, IReadOnlyList<string> fields, IReadOnlyDictionary<string, object?> parameters, ILogger logger, CancellationToken cancellationToken = default)`
**InListValidationRuleType** (`Fdw.Orchestration.Pipelines.TypeCollections.ValidationRuleTypes`)
- was: `override Task<IGenericResult<ValidationRuleResult>> Validate(IReadOnlyDictionary<string, object?> record, IReadOnlyList<string> fields, IReadOnlyDictionary<string, object?> parameters, CancellationToken cancellationToken = default)`
- now: `override Task<IGenericResult<ValidationRuleResult>> Validate(IReadOnlyDictionary<string, object?> record, IReadOnlyList<string> fields, IReadOnlyDictionary<string, object?> parameters, ILogger logger, CancellationToken cancellationToken = default)`
**LengthValidationRuleType** (`Fdw.Orchestration.Pipelines.TypeCollections.ValidationRuleTypes`)
- was: `override Task<IGenericResult<ValidationRuleResult>> Validate(IReadOnlyDictionary<string, object?> record, IReadOnlyList<string> fields, IReadOnlyDictionary<string, object?> parameters, CancellationToken cancellationToken = default)`
- now: `override Task<IGenericResult<ValidationRuleResult>> Validate(IReadOnlyDictionary<string, object?> record, IReadOnlyList<string> fields, IReadOnlyDictionary<string, object?> parameters, ILogger logger, CancellationToken cancellationToken = default)`
**RangeValidationRuleType** (`Fdw.Orchestration.Pipelines.TypeCollections.ValidationRuleTypes`)
- was: `override Task<IGenericResult<ValidationRuleResult>> Validate(IReadOnlyDictionary<string, object?> record, IReadOnlyList<string> fields, IReadOnlyDictionary<string, object?> parameters, CancellationToken cancellationToken = default)`
- now: `override Task<IGenericResult<ValidationRuleResult>> Validate(IReadOnlyDictionary<string, object?> record, IReadOnlyList<string> fields, IReadOnlyDictionary<string, object?> parameters, ILogger logger, CancellationToken cancellationToken = default)`
**RegexValidationRuleType** (`Fdw.Orchestration.Pipelines.TypeCollections.ValidationRuleTypes`)
- was: `override Task<IGenericResult<ValidationRuleResult>> Validate(IReadOnlyDictionary<string, object?> record, IReadOnlyList<string> fields, IReadOnlyDictionary<string, object?> parameters, CancellationToken cancellationToken = default)`
- now: `override Task<IGenericResult<ValidationRuleResult>> Validate(IReadOnlyDictionary<string, object?> record, IReadOnlyList<string> fields, IReadOnlyDictionary<string, object?> parameters, ILogger logger, CancellationToken cancellationToken = default)`
**RequiredValidationRuleType** (`Fdw.Orchestration.Pipelines.TypeCollections.ValidationRuleTypes`)
- was: `override Task<IGenericResult<ValidationRuleResult>> Validate(IReadOnlyDictionary<string, object?> record, IReadOnlyList<string> fields, IReadOnlyDictionary<string, object?> parameters, CancellationToken cancellationToken = default)`
- now: `override Task<IGenericResult<ValidationRuleResult>> Validate(IReadOnlyDictionary<string, object?> record, IReadOnlyList<string> fields, IReadOnlyDictionary<string, object?> parameters, ILogger logger, CancellationToken cancellationToken = default)`
**UniqueValidationRuleType** (`Fdw.Orchestration.Pipelines.TypeCollections.ValidationRuleTypes`)
- was: `override Task<IGenericResult<ValidationRuleResult>> Validate(IReadOnlyDictionary<string, object?> record, IReadOnlyList<string> fields, IReadOnlyDictionary<string, object?> parameters, CancellationToken cancellationToken = default)`
- now: `override Task<IGenericResult<ValidationRuleResult>> Validate(IReadOnlyDictionary<string, object?> record, IReadOnlyList<string> fields, IReadOnlyDictionary<string, object?> parameters, ILogger logger, CancellationToken cancellationToken = default)`

## Fdw.Schema.Abstractions

### Member signature changed (5)

**DatumTypeBase** (`Fdw.Schema`)
- was: `virtual bool IsReturned(bool includeMetadata, bool includeDescriptions, bool includeKeys)`
- now: `virtual bool IsReturned(bool includeMetadata, bool includeDescriptions, bool includeKeys, bool includePrivileged)`
**DbKeyDatumType** (`Fdw.Schema`)
- was: `override bool IsReturned(bool includeMetadata, bool includeDescriptions, bool includeKeys)`
- now: `override bool IsReturned(bool includeMetadata, bool includeDescriptions, bool includeKeys, bool includePrivileged)`
**DescriptiveDatumType** (`Fdw.Schema`)
- was: `override bool IsReturned(bool includeMetadata, bool includeDescriptions, bool includeKeys)`
- now: `override bool IsReturned(bool includeMetadata, bool includeDescriptions, bool includeKeys, bool includePrivileged)`
**IDatumType** (`Fdw.Schema`)
- was: `bool IsReturned(bool includeMetadata, bool includeDescriptions, bool includeKeys)`
- now: `bool IsReturned(bool includeMetadata, bool includeDescriptions, bool includeKeys, bool includePrivileged)`
**MetadataDatumType** (`Fdw.Schema`)
- was: `override bool IsReturned(bool includeMetadata, bool includeDescriptions, bool includeKeys)`
- now: `override bool IsReturned(bool includeMetadata, bool includeDescriptions, bool includeKeys, bool includePrivileged)`

## Fdw.Schema.Ddl

### Member signature changed (1)

**SchemaDefinitionDdlExtensions** (`Fdw.Schema.Ddl.Extensions`)
- was: `static IGenericResult<string> ToSqlScript<TProperty>(this ISchemaDefinition<TProperty> schema, IDdlGenerator generator, DdlGenerationOptions options) where TProperty: IPropertyDefinition`
- now: `static IGenericResult<string> ToSqlScript<TProperty>(this ISchemaDefinition<TProperty> schema, IDdlGenerator generator, DdlGenerationOptions options, ILogger logger) where TProperty: IPropertyDefinition`

## Fdw.Schema.Ddl.MsSql

### Member signature changed (4)

**IMsSqlDdlCommandHandler** (`Fdw.Schema.Ddl.MsSql.CommandHandlers`)
- was: `IGenericResult<string> Generate(IDdlCommand command)`
- now: `IGenericResult<string> Generate(IDdlCommand command, ILogger logger)`
**MsSqlDdlCommandHandlerBase** (`Fdw.Schema.Ddl.MsSql.CommandHandlers`)
- was: `abstract IGenericResult<string> Generate(IDdlCommand command)`
- now: `abstract IGenericResult<string> Generate(IDdlCommand command, ILogger logger)`
**MsSqlDdlCommandHandlerBase`1** (`Fdw.Schema.Ddl.MsSql.CommandHandlers`)
- was: `abstract IGenericResult<string> Write(TCommand command)`
- now: `abstract IGenericResult<string> Write(TCommand command, ILogger logger)`
**MsSqlDdlCommandHandlerBase`1** (`Fdw.Schema.Ddl.MsSql.CommandHandlers`)
- was: `sealed override IGenericResult<string> Generate(IDdlCommand command)`
- now: `sealed override IGenericResult<string> Generate(IDdlCommand command, ILogger logger)`

## Fdw.Security.Encryption

### Member signature changed (1)

**AesGcmEncryptionCommandExecutor** (`Fdw.Security.Encryption`)
- was: `AesGcmEncryptionCommandExecutor(ISecretManagerProvider secrets, TimeSpan cacheLifetime, ILogger<AesGcmEncryptionCommandExecutor>? logger = null)`
- now: `AesGcmEncryptionCommandExecutor(ISecretManagerProvider secrets, IAuthenticationContextAccessor authenticationContext, TimeSpan cacheLifetime, ILogger<AesGcmEncryptionCommandExecutor>? logger = null)` (FDW-9246)

## Fdw.Services

### Member signature changed (7)

**IRowDescriptions** (`Fdw.Services.Configuration`)
- was: `IGenericResult<IFilterNode> DescribedBy(string text)`
- now: `Task<IGenericResult<IFilterNode>> DescribedBy(string text, CancellationToken cancellationToken = default)`
**IDescriptionQueries** (`Fdw.Services.Descriptions`)
- was: `IGenericResult Take(IReadOnlyDictionary<string, object?> row, IJoinExpression join, string descriptionType, Guid thingId, Action<string> take)`
- now: `Task<IGenericResult> Take(IReadOnlyDictionary<string, object?> row, IJoinExpression join, string descriptionType, Guid thingId, Action<string> take, CancellationToken cancellationToken = default)`
**IDescriptionQueries** (`Fdw.Services.Descriptions`)
- was: `IGenericResult<IFilterNode> Describing(string keyField, string descriptionType, DomainSearch search)`
- now: `Task<IGenericResult<IFilterNode>> Describing(string keyField, string descriptionType, DomainSearch search, CancellationToken cancellationToken = default)`
**IDescriptionQueries** (`Fdw.Services.Descriptions`)
- was: `IGenericResult<IJoinExpression> OwnText(string descriptionType, string keyField)`
- now: `Task<IGenericResult<IJoinExpression>> OwnText(string descriptionType, string keyField, CancellationToken cancellationToken = default)`
**IDescriptionWriter** (`Fdw.Services.Descriptions`)
- was: `IGenericResult<string> Language()`
- now: `Task<IGenericResult<string>> Language(CancellationToken cancellationToken = default)`
**DomainServiceProviderBase`4** (`Fdw.Services`)
- was: `static IGenericResult<T> Cast<T>(IGenericResult<TService> result) where T: IGenericService`
- now: `static IGenericResult<T> Cast<T>(IGenericResult<TService> result, ILogger logger) where T: IGenericService`
**IConfigurationWriteGate`1** (`Fdw.Services.Configuration`)
- was: `IGenericResult AdmitsRemoval(Guid id)`
- now: `IGenericResult AdmitsRemoval(Guid id, string name)` (FDW-9293: the gate is asked of the name the id's stored row has)

## Fdw.Services.Abstractions

### Member removed (1)

**NullServiceFactory** (`Fdw.Services.Abstractions`)
- was: `static NullServiceFactory Instance { get }`
- now: removed

## Fdw.Services.Agents

### Member signature changed (1)

**AgentActionService** (`Fdw.Services.Agents`)
- was: `AgentActionService(IConfigurationGatewayProvider configurationGateways, ILogger<AgentActionService>? logger)`
- now: `AgentActionService(IConfigurationGatewayProvider configurationGateways, IAuthenticationContextAccessor authContext, IExecutionTenantScopes scopes, ILogger<AgentActionService>? logger)` (FDW-9247)

## Fdw.Services.Calculations.Abstractions

### Member signature changed (13)

**CalculationEntityBase`1** (`Fdw.Services.Calculations.Abstractions`)
- was: `sealed override IGenericResult ValidateConfiguration(IGenericConfiguration configuration)`
- now: `sealed override IGenericResult ValidateConfiguration(IGenericConfiguration configuration, ILogger logger)`
**CalculationEntityTypeBase** (`Fdw.Services.Calculations.Abstractions`)
- was: `abstract IGenericResult ValidateConfiguration(IGenericConfiguration configuration)`
- now: `abstract IGenericResult ValidateConfiguration(IGenericConfiguration configuration, ILogger logger)`
**CalculationNodeBase** (`Fdw.Services.Calculations.Abstractions.CalculationNodeOptions`)
- was: `static IGenericResult Invalid(CalculationNode node, string reason)`
- now: `static IGenericResult Invalid(CalculationNode node, ICalculationScope scope, string reason)`
**CalculationArrayBuilder** (`Fdw.Services.Calculations.Abstractions.Fluency`)
- was: `IGenericResult<CalculationArrayDefinition> Build(CalculationLimits limits)`
- was: `IGenericResult<CalculationArrayDefinition> Build(CalculationLimits limits, bool allowDateTimeResults)`
- now: `IGenericResult<CalculationArrayDefinition> Build(CalculationLimits limits, ILogger logger)`
- now: `IGenericResult<CalculationArrayDefinition> Build(CalculationLimits limits, ILogger logger, bool allowDateTimeResults)`
**ICalculationEntityType** (`Fdw.Services.Calculations.Abstractions`)
- was: `IGenericResult ValidateConfiguration(IGenericConfiguration configuration)`
- now: `IGenericResult ValidateConfiguration(IGenericConfiguration configuration, ILogger logger)`
**AggregateValueDefinition** (`Fdw.Services.Calculations.Abstractions.Sets`)
- was: `virtual IGenericResult<decimal?> Read(string output, object? raw)`
- now: `virtual IGenericResult<decimal?> Read(string output, object? raw, ILogger logger)`
**OutputRowContext** (`Fdw.Services.Calculations.Abstractions.Sets`)
- was: `OutputRowContext(string output, IReadOnlyDictionary<string, object?> record, IReadOnlyDictionary<string, decimal> computed)`
- now: `OutputRowContext(string output, IReadOnlyDictionary<string, object?> record, IReadOnlyDictionary<string, decimal> computed, ILogger logger)`
**SetFailure** (`Fdw.Services.Calculations.Abstractions.Sets`)
- was: `static IGenericResult Of(string code, string output, string reason)`
- was: `static IGenericResult<T> Of<T>(string code, string output, string reason)`
- now: `static IGenericResult Of(string code, ILogger logger, string output, string reason)`
- now: `static IGenericResult<T> Of<T>(string code, ILogger logger, string output, string reason)`
**SetNumbers** (`Fdw.Services.Calculations.Abstractions.Sets`)
- was: `static IGenericResult<decimal?> Read(string output, string column, object? raw)`
- now: `static IGenericResult<decimal?> Read(string output, string column, object? raw, ILogger logger)`
**SetRunScope** (`Fdw.Services.Calculations.Abstractions.Sets`)
- was: `SetRunScope(IReadOnlyDictionary<string, object?> scalars, IReadOnlyDictionary<string, IReadOnlyList<IReadOnlyDictionary<string, object?>>> tables, SetLimits limits)`
- now: `SetRunScope(IReadOnlyDictionary<string, object?> scalars, IReadOnlyDictionary<string, IReadOnlyList<IReadOnlyDictionary<string, object?>>> tables, SetLimits limits, ILogger logger)`
**CalculationArrayValidator** (`Fdw.Services.Calculations.Abstractions.Trees`)
- was: `static IGenericResult Validate(CalculationArrayDefinition array, CalculationLimits limits)`
- was: `static IGenericResult Validate(CalculationArrayDefinition array, CalculationLimits limits, bool allowDateTimeResults)`
- now: `static IGenericResult Validate(CalculationArrayDefinition array, CalculationLimits limits, ILogger logger)`
- now: `static IGenericResult Validate(CalculationArrayDefinition array, CalculationLimits limits, ILogger logger, bool allowDateTimeResults)`
**CalculationArrayValidator** (`Fdw.Services.Calculations.Abstractions.Trees`)
- was: `static IGenericResult<IReadOnlyDictionary<string, ICalculationValueKind>> ResultKinds(CalculationArrayDefinition array, CalculationLimits limits)`
- now: `static IGenericResult<IReadOnlyDictionary<string, ICalculationValueKind>> ResultKinds(CalculationArrayDefinition array, CalculationLimits limits, ILogger logger)`
**CalculationTreeJson** (`Fdw.Services.Calculations.Abstractions.Trees`)
- was: `static IGenericResult<CalculationNode> Read(string json)`
- now: `static IGenericResult<CalculationNode> Read(string json, ILogger logger)`

## Fdw.Services.Connections

### Member signature changed (9)

**ConnectionTypeBase`3** (`Fdw.Services.Connections`)
- was: `IGenericResult BindCredentials(IConnectionImplementationConfiguration configuration, string secretManagerName, IReadOnlyDictionary<string, string> secretKeyByField)`
- now: `IGenericResult BindCredentials(IConnectionImplementationConfiguration configuration, string secretManagerName, IReadOnlyDictionary<string, string> secretKeyByField, ILogger logger)`
**ConnectionTypeBase`3** (`Fdw.Services.Connections`)
- was: `IGenericResult<ConnectionCredentialSlots> CredentialSlots(IConnectionImplementationConfiguration configuration)`
- now: `IGenericResult<ConnectionCredentialSlots> CredentialSlots(IConnectionImplementationConfiguration configuration, ILogger logger)`
**ConnectionTypeBase`3** (`Fdw.Services.Connections`)
- was: `IGenericResult<bool> ReadsStoredSecret(IConnectionImplementationConfiguration configuration)`
- now: `IGenericResult<bool> ReadsStoredSecret(IConnectionImplementationConfiguration configuration, ILogger logger)`
**ConnectionTypeBase`3** (`Fdw.Services.Connections`)
- was: `IGenericResult<bool> UsesHostIdentity(IConnectionImplementationConfiguration configuration)`
- now: `IGenericResult<bool> UsesHostIdentity(IConnectionImplementationConfiguration configuration, ILogger logger)`
**ConnectionTypeBase`3** (`Fdw.Services.Connections`)
- was: `abstract IGenericResult BindCredentialReferences(TConfiguration configuration, string secretManagerName, IReadOnlyDictionary<string, string> secretKeyByField)`
- now: `abstract IGenericResult BindCredentialReferences(TConfiguration configuration, string secretManagerName, IReadOnlyDictionary<string, string> secretKeyByField, ILogger logger)`
**ConnectionTypeBase`3** (`Fdw.Services.Connections`)
- was: `abstract IGenericResult<ConnectionCredentialSlots> DescribeCredentials(TConfiguration configuration)`
- now: `abstract IGenericResult<ConnectionCredentialSlots> DescribeCredentials(TConfiguration configuration, ILogger logger)`
**ConnectionTypeBase`3** (`Fdw.Services.Connections`)
- was: `abstract IGenericResult<bool> DecideHostIdentity(TConfiguration configuration)`
- now: `abstract IGenericResult<bool> DecideHostIdentity(TConfiguration configuration, ILogger logger)`
**ConnectionTypeBase`3** (`Fdw.Services.Connections`)
- was: `abstract IGenericResult<bool> DecideReadsStoredSecret(TConfiguration configuration)`
- now: `abstract IGenericResult<bool> DecideReadsStoredSecret(TConfiguration configuration, ILogger logger)`
**ConnectionTypeBase`3** (`Fdw.Services.Connections`)
- was: `virtual IGenericResult<IDdlGenerator> DdlGenerator()`
- now: `virtual IGenericResult<IDdlGenerator> DdlGenerator(ILogger logger)`

## Fdw.Services.Connections.Abstractions

### Member signature changed (5)

**IConnectionType** (`Fdw.Services.Connections.Abstractions`)
- was: `IGenericResult BindCredentials(IConnectionImplementationConfiguration configuration, string secretManagerName, IReadOnlyDictionary<string, string> secretKeyByField)`
- now: `IGenericResult BindCredentials(IConnectionImplementationConfiguration configuration, string secretManagerName, IReadOnlyDictionary<string, string> secretKeyByField, ILogger logger)`
**IConnectionType** (`Fdw.Services.Connections.Abstractions`)
- was: `IGenericResult<ConnectionCredentialSlots> CredentialSlots(IConnectionImplementationConfiguration configuration)`
- now: `IGenericResult<ConnectionCredentialSlots> CredentialSlots(IConnectionImplementationConfiguration configuration, ILogger logger)`
**IConnectionType** (`Fdw.Services.Connections.Abstractions`)
- was: `IGenericResult<IDdlGenerator> DdlGenerator()`
- now: `IGenericResult<IDdlGenerator> DdlGenerator(ILogger logger)`
**IConnectionType** (`Fdw.Services.Connections.Abstractions`)
- was: `IGenericResult<bool> ReadsStoredSecret(IConnectionImplementationConfiguration configuration)`
- now: `IGenericResult<bool> ReadsStoredSecret(IConnectionImplementationConfiguration configuration, ILogger logger)`
**IConnectionType** (`Fdw.Services.Connections.Abstractions`)
- was: `IGenericResult<bool> UsesHostIdentity(IConnectionImplementationConfiguration configuration)`
- now: `IGenericResult<bool> UsesHostIdentity(IConnectionImplementationConfiguration configuration, ILogger logger)`

## Fdw.Services.Connections.Endpoints

### Type moved (1)

**ConnectionCredentialSecretName** (`Fdw.Services.Connections.Endpoints`)
- was: `public static class ConnectionCredentialSecretName in namespace Fdw.Services.Connections.Endpoints (assembly Fdw.Services.Connections.Endpoints)`
- now: `public static class ConnectionCredentialSecretName in namespace Fdw.Services.Connections (assembly Fdw.Services.Connections)` (FDW-9302)

### Member signature changed (2)

**ConnectionCredentialSecretName** (`Fdw.Services.Connections.Endpoints`)
- was: `static IGenericResult<string> Mint(string connectionName, string field)`
- now: `static IGenericResult<string> Mint(string connectionName, string field, ILogger logger)`
**ConnectionCredentialStore** (`Fdw.Services.Connections.Endpoints`)
- was: `static IGenericResult<IReadOnlyList<StoredSecret>> Owned(IConnectionType connectionType, IConnectionImplementationConfiguration connection)`
- now: `static IGenericResult<IReadOnlyList<StoredSecret>> Owned(IConnectionType connectionType, IConnectionImplementationConfiguration connection, ILogger logger)`

## Fdw.Services.Connections.Http

### Member signature changed (3)

**HttpProtocolTranslatorAdapter** (`Fdw.Services.Connections.Http`)
- was: `Task<IGenericResult<HttpRequestMessage>> Translate(IDataCommand command, IStorageContainer container, CancellationToken cancellationToken = default)`
- now: `Task<IGenericResult<HttpRequestMessage>> Translate(IDataCommand command, IStorageContainer container, ILogger logger, CancellationToken cancellationToken = default)`
**HttpTranslatorNotFound** (`Fdw.Services.Connections.Http`)
- was: `Task<IGenericResult<HttpRequestMessage>> Translate(IDataCommand command, IStorageContainer container, CancellationToken cancellationToken = default)`
- now: `Task<IGenericResult<HttpRequestMessage>> Translate(IDataCommand command, IStorageContainer container, ILogger logger, CancellationToken cancellationToken = default)`
**SoapProtocolBase** (`Fdw.Services.Connections.Http.Protocols`)
- was: `virtual IGenericResult CheckForSoapFault(XDocument doc)`
- now: `virtual IGenericResult CheckForSoapFault(XDocument doc, ILogger logger)`

## Fdw.Services.Connections.Http.Abstractions

### Member signature changed (2)

**HttpProtocolBase** (`Fdw.Services.Connections.Http.Abstractions.OptionTypes.HttpProtocolOptions`)
- was: `IGenericResult<HttpRequestMessage>? RefuseUnlistedCommandType(IDataCommand command)`
- now: `IGenericResult<HttpRequestMessage>? RefuseUnlistedCommandType(IDataCommand command, ILogger logger)`
**HttpProtocolBase** (`Fdw.Services.Connections.Http.Abstractions.OptionTypes.HttpProtocolOptions`)
- was: `IGenericResult<object?> ExtractRowsFromContent(string content, IStorageContainer container)`
- now: `IGenericResult<object?> ExtractRowsFromContent(string content, IStorageContainer container, ILogger logger)`

## Fdw.Services.Connections.MsSql

### Member signature changed (15)

**MsSqlAuthenticationConfiguration** (`Fdw.Services.Connections.MsSql.Authentication`)
- was: `IGenericResult<string> GetValue(IReadOnlyDictionary<string, string?> values, string name)`
- now: `IGenericResult<string> GetValue(IReadOnlyDictionary<string, string?> values, string name, ILogger logger)`
**MsSqlAuthenticationConfiguration** (`Fdw.Services.Connections.MsSql.Authentication`)
- was: `abstract IGenericResult Validate(IReadOnlyDictionary<string, string?> values)`
- now: `abstract IGenericResult Validate(IReadOnlyDictionary<string, string?> values, ILogger logger)`
**MsSqlAuthenticationConfiguration** (`Fdw.Services.Connections.MsSql.Authentication`)
- was: `abstract IGenericResult<string> BuildAuthFragment(IReadOnlyDictionary<string, string?> values, string? resolvedPassword)`
- now: `abstract IGenericResult<string> BuildAuthFragment(IReadOnlyDictionary<string, string?> values, string? resolvedPassword, ILogger logger)`
**MsSqlAuthenticationConfiguration** (`Fdw.Services.Connections.MsSql.Authentication`)
- was: `virtual IGenericResult<SecretRequirement> RequiredSecret(IReadOnlyDictionary<string, string?> values)`
- now: `virtual IGenericResult<SecretRequirement> RequiredSecret(IReadOnlyDictionary<string, string?> values, ILogger logger)`
**AzureCliConfiguration** (`Fdw.Services.Connections.MsSql.Authentication.Types`)
- was: `override IGenericResult Validate(IReadOnlyDictionary<string, string?> values)`
- now: `override IGenericResult Validate(IReadOnlyDictionary<string, string?> values, ILogger logger)`
**AzureCliConfiguration** (`Fdw.Services.Connections.MsSql.Authentication.Types`)
- was: `override IGenericResult<string> BuildAuthFragment(IReadOnlyDictionary<string, string?> values, string? resolvedPassword)`
- now: `override IGenericResult<string> BuildAuthFragment(IReadOnlyDictionary<string, string?> values, string? resolvedPassword, ILogger logger)`
**EntraIdConfiguration** (`Fdw.Services.Connections.MsSql.Authentication.Types`)
- was: `override IGenericResult Validate(IReadOnlyDictionary<string, string?> values)`
- now: `override IGenericResult Validate(IReadOnlyDictionary<string, string?> values, ILogger logger)`
**EntraIdConfiguration** (`Fdw.Services.Connections.MsSql.Authentication.Types`)
- was: `override IGenericResult<string> BuildAuthFragment(IReadOnlyDictionary<string, string?> values, string? resolvedPassword)`
- now: `override IGenericResult<string> BuildAuthFragment(IReadOnlyDictionary<string, string?> values, string? resolvedPassword, ILogger logger)`
**ManagedIdentityConfiguration** (`Fdw.Services.Connections.MsSql.Authentication.Types`)
- was: `override IGenericResult Validate(IReadOnlyDictionary<string, string?> values)`
- now: `override IGenericResult Validate(IReadOnlyDictionary<string, string?> values, ILogger logger)`
**ManagedIdentityConfiguration** (`Fdw.Services.Connections.MsSql.Authentication.Types`)
- was: `override IGenericResult<string> BuildAuthFragment(IReadOnlyDictionary<string, string?> values, string? resolvedPassword)`
- now: `override IGenericResult<string> BuildAuthFragment(IReadOnlyDictionary<string, string?> values, string? resolvedPassword, ILogger logger)`
**SqlAuthConfiguration** (`Fdw.Services.Connections.MsSql.Authentication.Types`)
- was: `override IGenericResult Validate(IReadOnlyDictionary<string, string?> values)`
- now: `override IGenericResult Validate(IReadOnlyDictionary<string, string?> values, ILogger logger)`
**SqlAuthConfiguration** (`Fdw.Services.Connections.MsSql.Authentication.Types`)
- was: `override IGenericResult<SecretRequirement> RequiredSecret(IReadOnlyDictionary<string, string?> values)`
- now: `override IGenericResult<SecretRequirement> RequiredSecret(IReadOnlyDictionary<string, string?> values, ILogger logger)`
**SqlAuthConfiguration** (`Fdw.Services.Connections.MsSql.Authentication.Types`)
- was: `override IGenericResult<string> BuildAuthFragment(IReadOnlyDictionary<string, string?> values, string? resolvedPassword)`
- now: `override IGenericResult<string> BuildAuthFragment(IReadOnlyDictionary<string, string?> values, string? resolvedPassword, ILogger logger)`
**WindowsAuthConfiguration** (`Fdw.Services.Connections.MsSql.Authentication.Types`)
- was: `override IGenericResult Validate(IReadOnlyDictionary<string, string?> values)`
- now: `override IGenericResult Validate(IReadOnlyDictionary<string, string?> values, ILogger logger)`
**WindowsAuthConfiguration** (`Fdw.Services.Connections.MsSql.Authentication.Types`)
- was: `override IGenericResult<string> BuildAuthFragment(IReadOnlyDictionary<string, string?> values, string? resolvedPassword)`
- now: `override IGenericResult<string> BuildAuthFragment(IReadOnlyDictionary<string, string?> values, string? resolvedPassword, ILogger logger)`

## Fdw.Services.Connections.PostgreSql

### Member signature changed (8)

**PostgreSqlAuthenticationConfiguration** (`Fdw.Services.Connections.PostgreSql.Authentication`)
- was: `abstract IGenericResult Validate(IReadOnlyDictionary<string, string?> values)`
- now: `abstract IGenericResult Validate(IReadOnlyDictionary<string, string?> values, ILogger logger)`
**PostgreSqlAuthenticationConfiguration** (`Fdw.Services.Connections.PostgreSql.Authentication`)
- was: `abstract IGenericResult<string> BuildAuthFragment(IReadOnlyDictionary<string, string?> values, string? resolvedPassword)`
- now: `abstract IGenericResult<string> BuildAuthFragment(IReadOnlyDictionary<string, string?> values, string? resolvedPassword, ILogger logger)`
**PostgreSqlAuthenticationConfiguration** (`Fdw.Services.Connections.PostgreSql.Authentication`)
- was: `virtual IGenericResult<SecretRequirement> RequiredSecret(IReadOnlyDictionary<string, string?> values)`
- now: `virtual IGenericResult<SecretRequirement> RequiredSecret(IReadOnlyDictionary<string, string?> values, ILogger logger)`
**NonePostgreSqlAuthentication** (`Fdw.Services.Connections.PostgreSql.Authentication.Types`)
- was: `override IGenericResult Validate(IReadOnlyDictionary<string, string?> values)`
- now: `override IGenericResult Validate(IReadOnlyDictionary<string, string?> values, ILogger logger)`
**NonePostgreSqlAuthentication** (`Fdw.Services.Connections.PostgreSql.Authentication.Types`)
- was: `override IGenericResult<string> BuildAuthFragment(IReadOnlyDictionary<string, string?> values, string? resolvedPassword)`
- now: `override IGenericResult<string> BuildAuthFragment(IReadOnlyDictionary<string, string?> values, string? resolvedPassword, ILogger logger)`
**PasswordPostgreSqlAuthentication** (`Fdw.Services.Connections.PostgreSql.Authentication.Types`)
- was: `override IGenericResult Validate(IReadOnlyDictionary<string, string?> values)`
- now: `override IGenericResult Validate(IReadOnlyDictionary<string, string?> values, ILogger logger)`
**PasswordPostgreSqlAuthentication** (`Fdw.Services.Connections.PostgreSql.Authentication.Types`)
- was: `override IGenericResult<SecretRequirement> RequiredSecret(IReadOnlyDictionary<string, string?> values)`
- now: `override IGenericResult<SecretRequirement> RequiredSecret(IReadOnlyDictionary<string, string?> values, ILogger logger)`
**PasswordPostgreSqlAuthentication** (`Fdw.Services.Connections.PostgreSql.Authentication.Types`)
- was: `override IGenericResult<string> BuildAuthFragment(IReadOnlyDictionary<string, string?> values, string? resolvedPassword)`
- now: `override IGenericResult<string> BuildAuthFragment(IReadOnlyDictionary<string, string?> values, string? resolvedPassword, ILogger logger)`

## Fdw.Services.Connections.RoslynWorkspace.Registration

### Member signature changed (1)

**RoslynWorkspaceConnectionProvider** (`Fdw.Services.Connections.RoslynWorkspace.Registration`)
- was: `RoslynWorkspaceConnectionProvider(IRoslynWorkspaceConnectionFactory factory, IRoslynWorkspaceFactory workspaceFactory)`
- now: `RoslynWorkspaceConnectionProvider(IRoslynWorkspaceConnectionFactory factory, IRoslynWorkspaceFactory workspaceFactory, ILogger<RoslynWorkspaceConnectionProvider>? logger = null)`

## Fdw.Services.Connections.Sql

### Member signature changed (9)

**SetBasedColumns** (`Fdw.Services.Connections.Sql`)
- was: `static IGenericMessage? Problem(BulkUpdateOptions options, IStorageContainer container)`
- was: `static IGenericMessage? Problem(BulkDeleteOptions options, IStorageContainer container)`
- now: `static IGenericMessage? Problem(BulkUpdateOptions options, IStorageContainer container, ILogger logger)`
- now: `static IGenericMessage? Problem(BulkDeleteOptions options, IStorageContainer container, ILogger logger)`
**SetBasedUnmatchedKeys** (`Fdw.Services.Connections.Sql`)
- was: `static IGenericResult<int?> SampleOf(IDataCommand command)`
- now: `static IGenericResult<int?> SampleOf(IDataCommand command, ILogger logger)`
**SetBasedUpsert** (`Fdw.Services.Connections.Sql`)
- was: `static IGenericMessage? Problem(UpsertOptions options, IStorageContainer container, string kind)`
- now: `static IGenericMessage? Problem(UpsertOptions options, IStorageContainer container, string kind, ILogger logger)`
**SettingsBoundTranslator`1** (`Fdw.Services.Connections.Sql`)
- was: `Task<IGenericResult<TCommand>> Translate(IDataCommand command, IStorageContainer container, CancellationToken cancellationToken = default)`
- now: `Task<IGenericResult<TCommand>> Translate(IDataCommand command, IStorageContainer container, ILogger logger, CancellationToken cancellationToken = default)`
**SqlDataCommandTranslatorBase`1** (`Fdw.Services.Connections.Sql`)
- was: `Task<IGenericResult<TCommand>> Translate(IDataCommand command, IStorageContainer container, TranslationSettings settings, CancellationToken cancellationToken = default)`
- now: `Task<IGenericResult<TCommand>> Translate(IDataCommand command, IStorageContainer container, TranslationSettings settings, ILogger logger, CancellationToken cancellationToken = default)`
**SqlDataCommandTranslatorBase`1** (`Fdw.Services.Connections.Sql`)
- was: `static (IGenericMessage? Refusal, string Sql) BuildUnionStatement(IQueryCommand query, IDataContainer container, ISqlDialect dialect, Action<string, object?> addParam)`
- now: `static (IGenericMessage? Refusal, string Sql) BuildUnionStatement(IQueryCommand query, IDataContainer container, ISqlDialect dialect, Action<string, object?> addParam, ILogger logger)`
**SqlDataCommandTranslatorBase`1** (`Fdw.Services.Connections.Sql`)
- was: `static IGenericMessage? GatheredRefusal(IReadOnlyList<IJoinExpression> joins, ISqlDialect dialect, string containerName)`
- now: `static IGenericMessage? GatheredRefusal(IReadOnlyList<IJoinExpression> joins, ISqlDialect dialect, string containerName, ILogger logger)`
**SqlDataCommandTranslatorBase`1** (`Fdw.Services.Connections.Sql`)
- was: `static IGenericMessage? JoinRefusal(IReadOnlyList<IJoinExpression> joins, string containerName)`
- now: `static IGenericMessage? JoinRefusal(IReadOnlyList<IJoinExpression> joins, string containerName, ILogger logger)`
**SqlDataCommandTranslatorBase`1** (`Fdw.Services.Connections.Sql`)
- was: `static string BuildSoftDeleteUpdate(string table, ISqlDialect dialect, SoftDeleteOptions options, IStorageContainer container, string now, string? filterPredicate, Action<string, object?> addParameter)`
- now: `static string BuildSoftDeleteUpdate(string table, ISqlDialect dialect, SoftDeleteOptions options, IStorageContainer container, string now, string? filterPredicate, Action<string, object?> addParameter, ILogger logger)`

## Fdw.Services.Connections.Sqlite

### Member signature changed (6)

**SqliteAuthenticationConfiguration** (`Fdw.Services.Connections.Sqlite.Authentication`)
- was: `abstract IGenericResult Validate(IReadOnlyDictionary<string, string?> values)`
- now: `abstract IGenericResult Validate(IReadOnlyDictionary<string, string?> values, ILogger logger)`
**SqliteAuthenticationConfiguration** (`Fdw.Services.Connections.Sqlite.Authentication`)
- was: `abstract IGenericResult<SecretRequirement> RequiredSecret(IReadOnlyDictionary<string, string?> values)`
- now: `abstract IGenericResult<SecretRequirement> RequiredSecret(IReadOnlyDictionary<string, string?> values, ILogger logger)`
**EncryptionKeySqliteAuthentication** (`Fdw.Services.Connections.Sqlite.Authentication.Types`)
- was: `override IGenericResult Validate(IReadOnlyDictionary<string, string?> values)`
- now: `override IGenericResult Validate(IReadOnlyDictionary<string, string?> values, ILogger logger)`
**EncryptionKeySqliteAuthentication** (`Fdw.Services.Connections.Sqlite.Authentication.Types`)
- was: `override IGenericResult<SecretRequirement> RequiredSecret(IReadOnlyDictionary<string, string?> values)`
- now: `override IGenericResult<SecretRequirement> RequiredSecret(IReadOnlyDictionary<string, string?> values, ILogger logger)`
**NoneSqliteAuthentication** (`Fdw.Services.Connections.Sqlite.Authentication.Types`)
- was: `override IGenericResult Validate(IReadOnlyDictionary<string, string?> values)`
- now: `override IGenericResult Validate(IReadOnlyDictionary<string, string?> values, ILogger logger)`
**NoneSqliteAuthentication** (`Fdw.Services.Connections.Sqlite.Authentication.Types`)
- was: `override IGenericResult<SecretRequirement> RequiredSecret(IReadOnlyDictionary<string, string?> values)`
- now: `override IGenericResult<SecretRequirement> RequiredSecret(IReadOnlyDictionary<string, string?> values, ILogger logger)`

## Fdw.Services.Data

### Member signature changed (17)

**CompoundDataSetType** (`Fdw.Services.Data`)
- was: `override IGenericResult<DataSetReach> Reads(IGenericConfiguration dataSet)`
- now: `override IGenericResult<DataSetReach> Reads(IGenericConfiguration dataSet, ILogger logger)`
**CompoundDataSetType** (`Fdw.Services.Data`)
- was: `override IGenericResult<DataSetReach> Writes(IGenericConfiguration dataSet)`
- now: `override IGenericResult<DataSetReach> Writes(IGenericConfiguration dataSet, ILogger logger)`
**DataStoreConfigurationProvider** (`Fdw.Services.Data`)
- was: `IGenericResult PermitWriteOf(Guid ownerTenantId)`
- now: `Task<IGenericResult> PermitWriteOf(Guid ownerTenantId, CancellationToken cancellationToken = default)`
**DiscoveryMethodBase** (`Fdw.Services.Data.Discovery`)
- was: `abstract IGenericResult Validate()`
- now: `abstract IGenericResult Validate(ILogger logger)`
**IDiscoveryMethod** (`Fdw.Services.Data.Discovery`)
- was: `IGenericResult Validate()`
- now: `IGenericResult Validate(ILogger logger)`
**AutoDiscovery** (`Fdw.Services.Data.Discovery.Types`)
- was: `override IGenericResult Validate()`
- now: `override IGenericResult Validate(ILogger logger)`
**FileDiscovery** (`Fdw.Services.Data.Discovery.Types`)
- was: `override IGenericResult Validate()`
- now: `override IGenericResult Validate(ILogger logger)`
**ManualDiscovery** (`Fdw.Services.Data.Discovery.Types`)
- was: `override IGenericResult Validate()`
- now: `override IGenericResult Validate(ILogger logger)`
**FederatedDataSetType** (`Fdw.Services.Data`)
- was: `override IGenericResult<DataSetReach> Reads(IGenericConfiguration dataSet)`
- now: `override IGenericResult<DataSetReach> Reads(IGenericConfiguration dataSet, ILogger logger)`
**FederatedDataSetType** (`Fdw.Services.Data`)
- was: `override IGenericResult<DataSetReach> Writes(IGenericConfiguration dataSet)`
- now: `override IGenericResult<DataSetReach> Writes(IGenericConfiguration dataSet, ILogger logger)`
**GraphDataSetType** (`Fdw.Services.Data`)
- was: `override IGenericResult<DataSetReach> Reads(IGenericConfiguration dataSet)`
- now: `override IGenericResult<DataSetReach> Reads(IGenericConfiguration dataSet, ILogger logger)`
**GraphDataSetType** (`Fdw.Services.Data`)
- was: `override IGenericResult<DataSetReach> Writes(IGenericConfiguration dataSet)`
- now: `override IGenericResult<DataSetReach> Writes(IGenericConfiguration dataSet, ILogger logger)`
**IDataStoreConfigurationProvider** (`Fdw.Services.Data`)
- was: `IGenericResult PermitWriteOf(Guid ownerTenantId)`
- now: `Task<IGenericResult> PermitWriteOf(Guid ownerTenantId, CancellationToken cancellationToken = default)`
**SimpleDataSetType** (`Fdw.Services.Data`)
- was: `override IGenericResult<DataSetReach> Reads(IGenericConfiguration dataSet)`
- now: `override IGenericResult<DataSetReach> Reads(IGenericConfiguration dataSet, ILogger logger)`
**SimpleDataSetType** (`Fdw.Services.Data`)
- was: `override IGenericResult<DataSetReach> Writes(IGenericConfiguration dataSet)`
- now: `override IGenericResult<DataSetReach> Writes(IGenericConfiguration dataSet, ILogger logger)`
**VariationDataSetType** (`Fdw.Services.Data`)
- was: `override IGenericResult<DataSetReach> Reads(IGenericConfiguration dataSet)`
- now: `override IGenericResult<DataSetReach> Reads(IGenericConfiguration dataSet, ILogger logger)`
**VariationDataSetType** (`Fdw.Services.Data`)
- was: `override IGenericResult<DataSetReach> Writes(IGenericConfiguration dataSet)`
- now: `override IGenericResult<DataSetReach> Writes(IGenericConfiguration dataSet, ILogger logger)`

### Member changed (1)

**DataStoreConfigurationProvider** (`Fdw.Services.Data`)
- was: `Task<IGenericResult<Guid>> TenantOf(Guid storeId, CancellationToken cancellationToken = default)`
- now: `override Task<IGenericResult<Guid>> TenantOf(Guid id, CancellationToken cancellationToken = default)`

### Parameter renamed (1)

**IDataStoreConfigurationProvider** (`Fdw.Services.Data`)
- was: `Task<IGenericResult<Guid>> TenantOf(Guid storeId, CancellationToken cancellationToken = default)`
- now: `Task<IGenericResult<Guid>> TenantOf(Guid id, CancellationToken cancellationToken = default)`

## Fdw.Services.Data.Endpoints

### Member signature changed (26)

**BuiltTransformationKind** (`Fdw.Services.Data.Endpoints`)
- was: `override IGenericResult Detail(ITransformationImplementationConfiguration transformation, TransformationPayload payload, TransformationKindContext context)`
- now: `override Task<IGenericResult> Detail(ITransformationImplementationConfiguration transformation, TransformationPayload payload, TransformationKindContext context, CancellationToken cancellationToken = default)`
**BuiltTransformationKind** (`Fdw.Services.Data.Endpoints`)
- was: `override IGenericResult<ITransformationImplementationConfiguration> Prepare(CreateTransformationRequest request, TransformationKindContext context)`
- now: `override Task<IGenericResult<ITransformationImplementationConfiguration>> Prepare(CreateTransformationRequest request, TransformationKindContext context, CancellationToken cancellationToken = default)`
**BuiltTransformationKind** (`Fdw.Services.Data.Endpoints`)
- was: `override IGenericResult<ITransformationImplementationConfiguration> PrepareUpdate(UpdateTransformationRequest request, ITransformationImplementationConfiguration existing, TransformationKindContext context)`
- now: `override Task<IGenericResult<ITransformationImplementationConfiguration>> PrepareUpdate(UpdateTransformationRequest request, ITransformationImplementationConfiguration existing, TransformationKindContext context, CancellationToken cancellationToken = default)`
**BuiltTransformationKind** (`Fdw.Services.Data.Endpoints`)
- was: `override void AddValueTypes(ITransformationImplementationConfiguration transformation, TransformationPayload payload, TransformationKindContext context)`
- now: `override Task AddValueTypes(ITransformationImplementationConfiguration transformation, TransformationPayload payload, TransformationKindContext context, CancellationToken cancellationToken = default)`
**CategoryRefusal** (`Fdw.Services.Data.Endpoints`)
- was: `static IGenericResult<TValue> Of<TValue>(string reason)`
- now: `static IGenericResult<TValue> Of<TValue>(string reason, ILogger logger)`
**CategoryRules** (`Fdw.Services.Data.Endpoints`)
- was: `static IGenericResult Move(CategoryTree tree, Guid categoryId, Guid? parentId)`
- now: `static IGenericResult Move(CategoryTree tree, Guid categoryId, Guid? parentId, ILogger logger)`
**CategoryRules** (`Fdw.Services.Data.Endpoints`)
- was: `static IGenericResult Scope(CategoryTree tree, Guid? parentId, Guid tenantId, Guid? visibilityGroupId)`
- now: `static IGenericResult Scope(CategoryTree tree, Guid? parentId, Guid tenantId, Guid? visibilityGroupId, ILogger logger)`
**CategoryRules** (`Fdw.Services.Data.Endpoints`)
- was: `static IGenericResult<Guid?> Parent(CategoryPayload payload, CategoryTree tree, Guid? currentParentId = null)`
- now: `static IGenericResult<Guid?> Parent(CategoryPayload payload, CategoryTree tree, ILogger logger, Guid? currentParentId = null)`
**DataOptionRuleServiceEndpointBase`2** (`Fdw.Services.Data.Endpoints`)
- was: `IGenericResult<DataOptionRulePageWindow> Window(int? page, int? pageSize)`
- now: `Task<IGenericResult<DataOptionRulePageWindow>> Window(int? page, int? pageSize, CancellationToken cancellationToken = default)`
**DateRangeStandInHandler** (`Fdw.Services.Data.Endpoints`)
- was: `override IGenericResult Validate(string dataSetName, string fieldName, SetDataSetFieldStandInRequest request)`
- now: `override IGenericResult Validate(string dataSetName, string fieldName, SetDataSetFieldStandInRequest request, ILogger logger)`
**DrawFromDataSetStandInHandler** (`Fdw.Services.Data.Endpoints`)
- was: `override IGenericResult Validate(string dataSetName, string fieldName, SetDataSetFieldStandInRequest request)`
- now: `override IGenericResult Validate(string dataSetName, string fieldName, SetDataSetFieldStandInRequest request, ILogger logger)`
**FieldTransformationKind** (`Fdw.Services.Data.Endpoints`)
- was: `override IGenericResult<ITransformationImplementationConfiguration> Prepare(CreateTransformationRequest request, TransformationKindContext context)`
- now: `override Task<IGenericResult<ITransformationImplementationConfiguration>> Prepare(CreateTransformationRequest request, TransformationKindContext context, CancellationToken cancellationToken = default)`
**FieldTransformationKind** (`Fdw.Services.Data.Endpoints`)
- was: `override IGenericResult<ITransformationImplementationConfiguration> PrepareUpdate(UpdateTransformationRequest request, ITransformationImplementationConfiguration existing, TransformationKindContext context)`
- now: `override Task<IGenericResult<ITransformationImplementationConfiguration>> PrepareUpdate(UpdateTransformationRequest request, ITransformationImplementationConfiguration existing, TransformationKindContext context, CancellationToken cancellationToken = default)`
**FixedValueStandInHandler** (`Fdw.Services.Data.Endpoints`)
- was: `override IGenericResult Validate(string dataSetName, string fieldName, SetDataSetFieldStandInRequest request)`
- now: `override IGenericResult Validate(string dataSetName, string fieldName, SetDataSetFieldStandInRequest request, ILogger logger)`
**IStandInHandler** (`Fdw.Services.Data.Endpoints`)
- was: `IGenericResult Validate(string dataSetName, string fieldName, SetDataSetFieldStandInRequest request)`
- now: `IGenericResult Validate(string dataSetName, string fieldName, SetDataSetFieldStandInRequest request, ILogger logger)`
**NumericRangeStandInHandler** (`Fdw.Services.Data.Endpoints`)
- was: `override IGenericResult Validate(string dataSetName, string fieldName, SetDataSetFieldStandInRequest request)`
- now: `override IGenericResult Validate(string dataSetName, string fieldName, SetDataSetFieldStandInRequest request, ILogger logger)`
**RegexPatternStandInHandler** (`Fdw.Services.Data.Endpoints`)
- was: `override IGenericResult Validate(string dataSetName, string fieldName, SetDataSetFieldStandInRequest request)`
- now: `override IGenericResult Validate(string dataSetName, string fieldName, SetDataSetFieldStandInRequest request, ILogger logger)`
**SequenceStandInHandler** (`Fdw.Services.Data.Endpoints`)
- was: `override IGenericResult Validate(string dataSetName, string fieldName, SetDataSetFieldStandInRequest request)`
- now: `override IGenericResult Validate(string dataSetName, string fieldName, SetDataSetFieldStandInRequest request, ILogger logger)`
**StandInHandlerBase** (`Fdw.Services.Data.Endpoints`)
- was: `abstract IGenericResult Validate(string dataSetName, string fieldName, SetDataSetFieldStandInRequest request)`
- now: `abstract IGenericResult Validate(string dataSetName, string fieldName, SetDataSetFieldStandInRequest request, ILogger logger)`
**StandInHandlerBase** (`Fdw.Services.Data.Endpoints`)
- was: `static IGenericResult Require(string dataSetName, string fieldName, string parameterNames, bool present)`
- now: `static IGenericResult Require(string dataSetName, string fieldName, string parameterNames, bool present, ILogger logger)`
**StandInHandlers** (`Fdw.Services.Data.Endpoints`)
- was: `static IGenericResult<IStandInHandler> For(string dataSetName, string fieldName, string strategy)`
- now: `static IGenericResult<IStandInHandler> For(string dataSetName, string fieldName, string strategy, ILogger logger)`
**TransformationKindBase** (`Fdw.Services.Data.Endpoints`)
- was: `abstract IGenericResult<ITransformationImplementationConfiguration> Prepare(CreateTransformationRequest request, TransformationKindContext context)`
- now: `abstract Task<IGenericResult<ITransformationImplementationConfiguration>> Prepare(CreateTransformationRequest request, TransformationKindContext context, CancellationToken cancellationToken = default)`
**TransformationKindBase** (`Fdw.Services.Data.Endpoints`)
- was: `abstract IGenericResult<ITransformationImplementationConfiguration> PrepareUpdate(UpdateTransformationRequest request, ITransformationImplementationConfiguration existing, TransformationKindContext context)`
- now: `abstract Task<IGenericResult<ITransformationImplementationConfiguration>> PrepareUpdate(UpdateTransformationRequest request, ITransformationImplementationConfiguration existing, TransformationKindContext context, CancellationToken cancellationToken = default)`
**TransformationKindBase** (`Fdw.Services.Data.Endpoints`)
- was: `virtual IGenericResult Detail(ITransformationImplementationConfiguration transformation, TransformationPayload payload, TransformationKindContext context)`
- now: `virtual Task<IGenericResult> Detail(ITransformationImplementationConfiguration transformation, TransformationPayload payload, TransformationKindContext context, CancellationToken cancellationToken = default)`
**TransformationKindBase** (`Fdw.Services.Data.Endpoints`)
- was: `virtual void AddValueTypes(ITransformationImplementationConfiguration transformation, TransformationPayload payload, TransformationKindContext context)`
- now: `virtual Task AddValueTypes(ITransformationImplementationConfiguration transformation, TransformationPayload payload, TransformationKindContext context, CancellationToken cancellationToken = default)`
**WeightedPickStandInHandler** (`Fdw.Services.Data.Endpoints`)
- was: `override IGenericResult Validate(string dataSetName, string fieldName, SetDataSetFieldStandInRequest request)`
- now: `override IGenericResult Validate(string dataSetName, string fieldName, SetDataSetFieldStandInRequest request, ILogger logger)`

## Fdw.Services.Descriptions

### Member signature changed (4)

**DescriptionQueries** (`Fdw.Services.Descriptions`)
- was: `IGenericResult Take(IReadOnlyDictionary<string, object?> row, IJoinExpression join, string descriptionType, Guid thingId, Action<string> take)`
- now: `Task<IGenericResult> Take(IReadOnlyDictionary<string, object?> row, IJoinExpression join, string descriptionType, Guid thingId, Action<string> take, CancellationToken cancellationToken = default)`
**DescriptionQueries** (`Fdw.Services.Descriptions`)
- was: `IGenericResult<IFilterNode> Describing(string keyField, string descriptionType, DomainSearch search)`
- now: `Task<IGenericResult<IFilterNode>> Describing(string keyField, string descriptionType, DomainSearch search, CancellationToken cancellationToken = default)`
**DescriptionQueries** (`Fdw.Services.Descriptions`)
- was: `IGenericResult<IJoinExpression> OwnText(string descriptionType, string keyField)`
- now: `Task<IGenericResult<IJoinExpression>> OwnText(string descriptionType, string keyField, CancellationToken cancellationToken = default)`
**DescriptionService** (`Fdw.Services.Descriptions`)
- was: `IGenericResult<string> Language()`
- now: `Task<IGenericResult<string>> Language(CancellationToken cancellationToken = default)`

## Fdw.Services.Descriptions.Abstractions

### Member signature changed (1)

**IDescriptionService** (`Fdw.Services.Descriptions.Abstractions`)
- was: `IGenericResult<string> Language()`
- now: `Task<IGenericResult<string>> Language(CancellationToken cancellationToken = default)`

## Fdw.Services.Etl

### Type removed (5)

**ClaimUseKindBase** (`Fdw.Services.Etl.Execution`)
- was: `abstract class ClaimUseKindBase`
- removed in `6a2958bb81` (FDW-9066; "pipelines: nothing a run writes decides whether it starts or waits (FDW-9066)")
- why it stays removed: the write-key claim model is retired (nothing a run writes decides whether it starts or waits), so nothing reads or writes a write key; the parameters that went served write-key resolution only, so a 1.8.0 overload would carry dead parameters and DI would pick it over the new constructor (fdw181-pack-run, FDW-9066)
**ClaimUseKinds** (`Fdw.Services.Etl.Execution`)
- was: `abstract class ClaimUseKinds`
- removed in `6a2958bb81` (FDW-9066; "pipelines: nothing a run writes decides whether it starts or waits (FDW-9066)")
- why it stays removed: the write-key claim model is retired (nothing a run writes decides whether it starts or waits), so nothing reads or writes a write key; the parameters that went served write-key resolution only, so a 1.8.0 overload would carry dead parameters and DI would pick it over the new constructor (fdw181-pack-run, FDW-9066)
**ContainerClaimUseKind** (`Fdw.Services.Etl.Execution`)
- was: `sealed class ContainerClaimUseKind`
- removed in `6a2958bb81` (FDW-9066; "pipelines: nothing a run writes decides whether it starts or waits (FDW-9066)")
- why it stays removed: the write-key claim model is retired (nothing a run writes decides whether it starts or waits), so nothing reads or writes a write key; the parameters that went served write-key resolution only, so a 1.8.0 overload would carry dead parameters and DI would pick it over the new constructor (fdw181-pack-run, FDW-9066)
**DataSetClaimUseKind** (`Fdw.Services.Etl.Execution`)
- was: `sealed class DataSetClaimUseKind`
- removed in `6a2958bb81` (FDW-9066; "pipelines: nothing a run writes decides whether it starts or waits (FDW-9066)")
- why it stays removed: the write-key claim model is retired (nothing a run writes decides whether it starts or waits), so nothing reads or writes a write key; the parameters that went served write-key resolution only, so a 1.8.0 overload would carry dead parameters and DI would pick it over the new constructor (fdw181-pack-run, FDW-9066)
**IClaimUseKind** (`Fdw.Services.Etl.Execution`)
- was: `interface IClaimUseKind`
- removed in `6a2958bb81` (FDW-9066; "pipelines: nothing a run writes decides whether it starts or waits (FDW-9066)")
- why it stays removed: the write-key claim model is retired (nothing a run writes decides whether it starts or waits), so nothing reads or writes a write key; the parameters that went served write-key resolution only, so a 1.8.0 overload would carry dead parameters and DI would pick it over the new constructor (fdw181-pack-run, FDW-9066)

### Member removed (7)

**PipelineRunClaimKeys** (`Fdw.Services.Etl.Execution.Claims`)
- was: `static IGenericResult<PipelineRunClaimKey> Write(string connection, string path, string container, ILogger logger)`
- now: removed
**PipelineRunClaimKeys** (`Fdw.Services.Etl.Execution.Claims`)
- was: `static IGenericResult<PipelineRunClaimKey> WriteOf(string key, ILogger logger)`
- now: removed
**PipelineRunClaimSettings** (`Fdw.Services.Etl.Execution.Claims`)
- was: `static IEnumerable<IGenericMessage> Gaps(IServiceProvider services, ILogger logger)`
- now: removed
**PipelineRunClaim** (`Fdw.Services.Etl.Execution`)
- was: `IReadOnlySet<string> WriteKeys { get init }`
- now: removed
**PipelineRunClaim** (`Fdw.Services.Etl.Execution`)
- was: `static PipelineRunClaim Writing(PipelineRunIdentity run, IEnumerable<string> writeKeys, PipelineRunLimitValues limits, PipelineRunCap? cap)`
- now: removed
**PipelineRunSchedulerLog** (`Fdw.Services.Etl.Execution`)
- was: `static IGenericMessage WriteTargetUnresolved(ILogger logger, string pipelineName, string kind, string name)`
- now: removed
**PipelineRunClaimLog** (`Fdw.Services.Etl.Logging`)
- was: `static IGenericMessage WriteKeyPartMissing(ILogger logger, string part)`
- now: removed

### Member signature changed (7)

**PipelineRunClaiming** (`Fdw.Services.Etl.Execution.Claims`)
- was: `PipelineRunClaiming(IPipelineConfigurationProvider pipelines, IEffectiveSettingsProvider settings, IPipelineRunClaimService claims, PipelineRunClaimSettings claimSettings, IHostEnvironment environment, ISlotRole slot, TimeProvider clock, IDataSetConfigurationProvider? dataSets = null, IDataStoreProvider? dataStores = null, ILogger<PipelineRunClaiming>? logger = null, PipelineRunScheduler? scheduler = null)`
- now: `PipelineRunClaiming(IPipelineConfigurationProvider pipelines, IEffectiveSettingsProvider settings, IPipelineRunClaimService claims, PipelineRunClaimSettings claimSettings, IHostEnvironment environment, ISlotRole slot, TimeProvider clock, ILogger<PipelineRunClaiming>? logger = null, PipelineRunScheduler? scheduler = null)`
**PipelineRunClaim** (`Fdw.Services.Etl.Execution`)
- was: `PipelineRunClaim(PipelineRunIdentity Run, IReadOnlySet<string> WriteKeys, int ServerLimit, int TenantLimit, PipelineRunCap? Cap)`
- now: `PipelineRunClaim(PipelineRunIdentity Run, int ServerLimit, int TenantLimit, PipelineRunCap? Cap)`
**PipelineRunClaims** (`Fdw.Services.Etl.Execution`)
- was: `static Task<IGenericResult<PipelineRunClaim>> For(PipelineExecutionRequest request, IPipelineImplementationConfiguration? configuration, LoadTargetResolver targets, PipelineRunLimitValues limits, ILogger logger, CancellationToken cancellationToken = default)`
- now: `static IGenericResult<PipelineRunClaim> For(PipelineExecutionRequest request, IPipelineImplementationConfiguration? configuration, PipelineRunLimitValues limits, ILogger logger)`
**GraphPipelineProvider** (`Fdw.Services.Etl.Graphs`)
- was: `GraphPipelineProvider(IGraphPipelineFactory factory)`
- now: `GraphPipelineProvider(IGraphPipelineFactory factory, ILogger<GraphPipelineProvider>? logger = null)`
**ScriptRefusal** (`Fdw.Services.Etl.Scripts`)
- was: `static IGenericResult<TValue> Of<TValue>(string reason)`
- now: `static IGenericResult<TValue> Of<TValue>(string reason, ILogger logger)`
**WebhookCallRefusal** (`Fdw.Services.Etl.Webhooks`)
- was: `static IGenericResult<TValue> Of<TValue>(string reason)`
- now: `static IGenericResult<TValue> Of<TValue>(string reason, ILogger logger)`
**WebhookRefusal** (`Fdw.Services.Etl.Webhooks`)
- was: `static IGenericResult<TValue> Of<TValue>(string reason)`
- now: `static IGenericResult<TValue> Of<TValue>(string reason, ILogger logger)`

## Fdw.Services.Etl.Abstractions

### Type removed (1)

**SharedTableRunWaitReason** (`Fdw.Services.Etl.Abstractions.OptionTypes`)
- was: `sealed class SharedTableRunWaitReason`
- removed in `fb6816f40c` (FDW-9066; "pipelines: remove the SharedTable wait reason; CHANGELOG names the swap overlap (FDW-9066 ")
- why it stays removed: the write-key claim model is retired (nothing a run writes decides whether it starts or waits), so nothing reads or writes a write key; the parameters that went served write-key resolution only, so a 1.8.0 overload would carry dead parameters and DI would pick it over the new constructor (fdw181-pack-run, FDW-9066)

## Fdw.Services.ExternalIdentityProviders

### Member signature changed (1)

**ClaimMappedProvisionerProvider** (`Fdw.Services.ExternalIdentityProviders.ClaimMapped`)
- was: `ClaimMappedProvisionerProvider(IClaimMappedProvisionerFactory factory)`
- now: `ClaimMappedProvisionerProvider(IClaimMappedProvisionerFactory factory, ILogger<ClaimMappedProvisionerProvider>? logger = null)`

## Fdw.Services.Identity

### Member signature changed (2)

**IdentityTokenCache** (`Fdw.Services.Identity`)
- was: `Task<IGenericResult<IssuedIdentityToken>> GetOrAcquire(string configurationName, IdentityTokenRequest request, Func<CancellationToken, Task<IGenericResult<IssuedIdentityToken>>> acquire, CancellationToken cancellationToken = default)`
- now: `Task<IGenericResult<IssuedIdentityToken>> GetOrAcquire(IdentityTokenKey key, Func<CancellationToken, Task<IGenericResult<IssuedIdentityToken>>> acquire, CancellationToken cancellationToken = default)` (FDW-9304)
**IdentityTokenCache** (`Fdw.Services.Identity`)
- was: `void Invalidate(string configurationName, IdentityTokenRequest request)`
- now: `void Invalidate(IdentityTokenKey key)` (FDW-9304)

## Fdw.Services.Identity.Abstractions

### Member signature changed (2)

**IIdentityTokenCache** (`Fdw.Services.Identity.Abstractions`)
- was: `Task<IGenericResult<IssuedIdentityToken>> GetOrAcquire(string configurationName, IdentityTokenRequest request, Func<CancellationToken, Task<IGenericResult<IssuedIdentityToken>>> acquire, CancellationToken cancellationToken = default)`
- now: `Task<IGenericResult<IssuedIdentityToken>> GetOrAcquire(IdentityTokenKey key, Func<CancellationToken, Task<IGenericResult<IssuedIdentityToken>>> acquire, CancellationToken cancellationToken = default)` (FDW-9304)
**IIdentityTokenCache** (`Fdw.Services.Identity.Abstractions`)
- was: `void Invalidate(string configurationName, IdentityTokenRequest request)`
- now: `void Invalidate(IdentityTokenKey key)` (FDW-9304)

## Fdw.Services.Identity.ClientCredentials

### Member signature changed (2)

**ClientCredentialsIdentityProvider** (`Fdw.Services.Identity.ClientCredentials`)
- was: `ClientCredentialsIdentityProvider(IClientCredentialsIdentityFactory factory)`
- now: `ClientCredentialsIdentityProvider(IClientCredentialsIdentityFactory factory, ILogger<ClientCredentialsIdentityProvider>? logger = null)`
**ClientCredentialsIdentityService** (`Fdw.Services.Identity.ClientCredentials`)
- was: `ClientCredentialsIdentityService(ILogger<ClientCredentialsIdentityService>? logger, ClientCredentialsConfiguration configuration, OAuth2TokenEndpointClient tokenEndpoint, ISecretManagerProvider secretManagers)`
- now: `ClientCredentialsIdentityService(ILogger<ClientCredentialsIdentityService>? logger, ClientCredentialsConfiguration configuration, OAuth2TokenEndpointClient tokenEndpoint, ISecretManagerProvider secretManagers, IAuthenticationContextAccessor authenticationContext)` (FDW-9246)

## Fdw.Services.Identity.Endpoints

### Type declaration changed (1)

**CreateIdentityEndpointBase<TConfig, TRequest>** (`Fdw.Services.Identity.Endpoints`)
- was: `abstract class CreateIdentityEndpointBase<TConfig, TRequest> where TConfig : class, IIdentityServiceImplementationConfiguration where TRequest : CreateIdentityRequest, new()`
- now: `abstract class CreateIdentityEndpointBase<TConfig, TRequest> where TConfig : class, IIdentityServiceImplementationConfiguration, IIdentityTokenAddress, ISecretReference where TRequest : CreateIdentityRequest, new()` (FDW-9223, FDW-9226)

## Fdw.Services.Identity.JwtAssertion

### Member signature changed (1)

**JwtAssertionIdentityProvider** (`Fdw.Services.Identity.JwtAssertion`)
- was: `JwtAssertionIdentityProvider(IJwtAssertionIdentityFactory factory)`
- now: `JwtAssertionIdentityProvider(IJwtAssertionIdentityFactory factory, ILogger<JwtAssertionIdentityProvider>? logger = null)`

## Fdw.Services.Messaging

### Member signature changed (2)

**AccessRequestService** (`Fdw.Services.Messaging`)
- was: `AccessRequestService(ILogger<AccessRequestService> logger, IDataGatewayProvider dataGateways, IMessagingConfigurationProvider messaging, IMessageService messageService)`
- now: `AccessRequestService(ILogger<AccessRequestService> logger, IDataGatewayProvider dataGateways, IMessagingConfigurationProvider messaging, IMessageService messageService, IAuthenticationContextAccessor authContext, IExecutionTenantScopes scopes)` (FDW-9215)
**MessageService** (`Fdw.Services.Messaging`)
- was: `MessageService(ILogger<MessageService> logger, IDataGatewayProvider dataGateways, IMessagingConfigurationProvider messaging, IHubContext<MessageHub, IMessageHubClient> hubContext, IAuthenticationContextAccessor authContext)`
- now: `MessageService(ILogger<MessageService> logger, IDataGatewayProvider dataGateways, IMessagingConfigurationProvider messaging, IHubContext<MessageHub, IMessageHubClient> hubContext, IAuthenticationContextAccessor authContext, IExecutionTenantScopes scopes)` (FDW-9215)

## Fdw.Services.Multitenancy.Abstractions

### Member signature changed (2)

**ICrossTenantChangePolicy** (`Fdw.Services.Multitenancy.Abstractions`)
- was: `IGenericResult Permit(string changeName, Guid ownerTenantId, Guid? actorTenantId)`
- now: `Task<IGenericResult> Permit(string changeName, Guid ownerTenantId, Guid? actorTenantId, CancellationToken cancellationToken = default)`
**IWorkspaceFoundingPolicy** (`Fdw.Services.Multitenancy.Abstractions`)
- was: `IGenericResult<bool> FoundingMakesDefaultWorkspace()`
- now: `Task<IGenericResult<bool>> FoundingMakesDefaultWorkspace(CancellationToken cancellationToken = default)`

## Fdw.Services.Notifications.Abstractions

### Member signature changed (16)

**ConsecutiveFailuresCondition** (`Fdw.Services.Notifications.Abstractions`)
- was: `override IGenericResult<bool> Evaluate(NotificationContext context)`
- now: `override IGenericResult<bool> Evaluate(NotificationContext context, ILogger logger)`
**ContainsValueOperator** (`Fdw.Services.Notifications.Abstractions`)
- was: `override IGenericResult<bool> Compare(string ruleName, string actualValue, string comparisonValue)`
- now: `override IGenericResult<bool> Compare(string ruleName, string actualValue, string comparisonValue, ILogger logger)`
**DurationExceededCondition** (`Fdw.Services.Notifications.Abstractions`)
- was: `override IGenericResult<bool> Evaluate(NotificationContext context)`
- now: `override IGenericResult<bool> Evaluate(NotificationContext context, ILogger logger)`
**EndsWithValueOperator** (`Fdw.Services.Notifications.Abstractions`)
- was: `override IGenericResult<bool> Compare(string ruleName, string actualValue, string comparisonValue)`
- now: `override IGenericResult<bool> Compare(string ruleName, string actualValue, string comparisonValue, ILogger logger)`
**EqualValueOperator** (`Fdw.Services.Notifications.Abstractions`)
- was: `override IGenericResult<bool> Compare(string ruleName, string actualValue, string comparisonValue)`
- now: `override IGenericResult<bool> Compare(string ruleName, string actualValue, string comparisonValue, ILogger logger)`
**ExecutionStatusCondition** (`Fdw.Services.Notifications.Abstractions`)
- was: `override IGenericResult<bool> Evaluate(NotificationContext context)`
- now: `override IGenericResult<bool> Evaluate(NotificationContext context, ILogger logger)`
**INotificationConditionType** (`Fdw.Services.Notifications.Abstractions`)
- was: `IGenericResult<bool> Evaluate(NotificationContext context)`
- now: `IGenericResult<bool> Evaluate(NotificationContext context, ILogger logger)`
**INotificationValueOperator** (`Fdw.Services.Notifications.Abstractions`)
- was: `IGenericResult<bool> Compare(string ruleName, string actualValue, string comparisonValue)`
- now: `IGenericResult<bool> Compare(string ruleName, string actualValue, string comparisonValue, ILogger logger)`
**NotEqualValueOperator** (`Fdw.Services.Notifications.Abstractions`)
- was: `override IGenericResult<bool> Compare(string ruleName, string actualValue, string comparisonValue)`
- now: `override IGenericResult<bool> Compare(string ruleName, string actualValue, string comparisonValue, ILogger logger)`
**NotificationConditionTypeBase** (`Fdw.Services.Notifications.Abstractions`)
- was: `abstract IGenericResult<bool> Evaluate(NotificationContext context)`
- now: `abstract IGenericResult<bool> Evaluate(NotificationContext context, ILogger logger)`
**NotificationValueOperatorBase** (`Fdw.Services.Notifications.Abstractions`)
- was: `abstract IGenericResult<bool> Compare(string ruleName, string actualValue, string comparisonValue)`
- now: `abstract IGenericResult<bool> Compare(string ruleName, string actualValue, string comparisonValue, ILogger logger)`
**OrderingValueOperatorBase** (`Fdw.Services.Notifications.Abstractions`)
- was: `sealed override IGenericResult<bool> Compare(string ruleName, string actualValue, string comparisonValue)`
- now: `sealed override IGenericResult<bool> Compare(string ruleName, string actualValue, string comparisonValue, ILogger logger)`
**RetryThresholdCondition** (`Fdw.Services.Notifications.Abstractions`)
- was: `override IGenericResult<bool> Evaluate(NotificationContext context)`
- now: `override IGenericResult<bool> Evaluate(NotificationContext context, ILogger logger)`
**StartsWithValueOperator** (`Fdw.Services.Notifications.Abstractions`)
- was: `override IGenericResult<bool> Compare(string ruleName, string actualValue, string comparisonValue)`
- now: `override IGenericResult<bool> Compare(string ruleName, string actualValue, string comparisonValue, ILogger logger)`
**TimeWindowCondition** (`Fdw.Services.Notifications.Abstractions`)
- was: `override IGenericResult<bool> Evaluate(NotificationContext context)`
- now: `override IGenericResult<bool> Evaluate(NotificationContext context, ILogger logger)`
**ValueCondition** (`Fdw.Services.Notifications.Abstractions`)
- was: `override IGenericResult<bool> Evaluate(NotificationContext context)`
- now: `override IGenericResult<bool> Evaluate(NotificationContext context, ILogger logger)`

## Fdw.Services.Pipelines.Endpoints

### Member signature changed (17)

**ColumnListSettingReader** (`Fdw.Services.Pipelines.Endpoints`)
- was: `override IGenericResult Read(PipelineComponentConfiguration component, StageMember setting, JsonElement value, IReadOnlyDictionary<string, Guid> transformationIds)`
- now: `override IGenericResult Read(PipelineComponentConfiguration component, StageMember setting, JsonElement value, IReadOnlyDictionary<string, Guid> transformationIds, ILogger logger)`
**FieldMapsSettingReader** (`Fdw.Services.Pipelines.Endpoints`)
- was: `override IGenericResult Read(PipelineComponentConfiguration component, StageMember setting, JsonElement value, IReadOnlyDictionary<string, Guid> transformationIds)`
- now: `override IGenericResult Read(PipelineComponentConfiguration component, StageMember setting, JsonElement value, IReadOnlyDictionary<string, Guid> transformationIds, ILogger logger)`
**GraphPayloadReader** (`Fdw.Services.Pipelines.Endpoints`)
- was: `static IGenericResult<GraphPipelineConfiguration> Read(GraphPayload payload, Guid id)`
- was: `static IGenericResult<GraphPipelineConfiguration> Read(GraphPayload payload, Guid id, IReadOnlyDictionary<string, Guid> transformationIds)`
- now: `static IGenericResult<GraphPipelineConfiguration> Read(GraphPayload payload, Guid id, ILogger logger)`
- now: `static IGenericResult<GraphPipelineConfiguration> Read(GraphPayload payload, Guid id, IReadOnlyDictionary<string, Guid> transformationIds, ILogger logger)`
**GraphPayloadReader** (`Fdw.Services.Pipelines.Endpoints`)
- was: `static IGenericResult<GraphPipelineConfiguration> ReadDraft(GraphPayload payload, Guid id, List<GraphProblem> problems, List<IGenericMessage> notes)`
- was: `static IGenericResult<GraphPipelineConfiguration> ReadDraft(GraphPayload payload, Guid id, List<GraphProblem> problems, List<IGenericMessage> notes, IReadOnlyDictionary<string, Guid> transformationIds)`
- was: `static IGenericResult<GraphPipelineConfiguration> ReadDraft(GraphPayload payload, Guid id, List<GraphProblem> problems)`
- was: `static IGenericResult<GraphPipelineConfiguration> ReadDraft(GraphPayload payload, Guid id, List<GraphProblem> problems, IReadOnlyDictionary<string, Guid> transformationIds)`
- now: `static IGenericResult<GraphPipelineConfiguration> ReadDraft(GraphPayload payload, Guid id, List<GraphProblem> problems, List<IGenericMessage> notes, ILogger logger)`
- now: `static IGenericResult<GraphPipelineConfiguration> ReadDraft(GraphPayload payload, Guid id, List<GraphProblem> problems, List<IGenericMessage> notes, IReadOnlyDictionary<string, Guid> transformationIds, ILogger logger)`
- now: `static IGenericResult<GraphPipelineConfiguration> ReadDraft(GraphPayload payload, Guid id, List<GraphProblem> problems, ILogger logger)`
- now: `static IGenericResult<GraphPipelineConfiguration> ReadDraft(GraphPayload payload, Guid id, List<GraphProblem> problems, IReadOnlyDictionary<string, Guid> transformationIds, ILogger logger)`
**GraphRead** (`Fdw.Services.Pipelines.Endpoints`)
- was: `static Task<IGenericResult<GraphPayload>> Read(IPipelineConfigurationProvider provider, string name, CancellationToken ct)`
- now: `static Task<IGenericResult<GraphPayload>> Read(IPipelineConfigurationProvider provider, string name, ILogger logger, CancellationToken ct)`
**GraphRead** (`Fdw.Services.Pipelines.Endpoints`)
- was: `static Task<IGenericResult<GraphPayload?>> Find(IPipelineConfigurationProvider provider, string name, CancellationToken ct)`
- now: `static Task<IGenericResult<GraphPayload?>> Find(IPipelineConfigurationProvider provider, string name, ILogger logger, CancellationToken ct)`
**GraphRefusal** (`Fdw.Services.Pipelines.Endpoints`)
- was: `static IGenericResult<TValue> From<TValue>(IGenericResult failure)`
- now: `static IGenericResult<TValue> From<TValue>(IGenericResult failure, ILogger logger)`
**GraphRefusal** (`Fdw.Services.Pipelines.Endpoints`)
- was: `static IGenericResult<TValue> Of<TValue>(string reason)`
- now: `static IGenericResult<TValue> Of<TValue>(string reason, ILogger logger)`
**ISettingReader** (`Fdw.Services.Pipelines.Endpoints`)
- was: `IGenericResult Read(PipelineComponentConfiguration component, StageMember setting, JsonElement value, IReadOnlyDictionary<string, Guid> transformationIds)`
- now: `IGenericResult Read(PipelineComponentConfiguration component, StageMember setting, JsonElement value, IReadOnlyDictionary<string, Guid> transformationIds, ILogger logger)`
**InputMappingsSettingReader** (`Fdw.Services.Pipelines.Endpoints`)
- was: `override IGenericResult Read(PipelineComponentConfiguration component, StageMember setting, JsonElement value, IReadOnlyDictionary<string, Guid> transformationIds)`
- now: `override IGenericResult Read(PipelineComponentConfiguration component, StageMember setting, JsonElement value, IReadOnlyDictionary<string, Guid> transformationIds, ILogger logger)`
**ParametersSettingReader** (`Fdw.Services.Pipelines.Endpoints`)
- was: `override IGenericResult Read(PipelineComponentConfiguration component, StageMember setting, JsonElement value, IReadOnlyDictionary<string, Guid> transformationIds)`
- now: `override IGenericResult Read(PipelineComponentConfiguration component, StageMember setting, JsonElement value, IReadOnlyDictionary<string, Guid> transformationIds, ILogger logger)`
**ScriptPayloadReader** (`Fdw.Services.Pipelines.Endpoints`)
- was: `static IGenericResult<SqlScriptConfiguration> Read(ScriptPayload payload, Guid id)`
- now: `static IGenericResult<SqlScriptConfiguration> Read(ScriptPayload payload, Guid id, ILogger logger)`
**SettingReaderBase** (`Fdw.Services.Pipelines.Endpoints`)
- was: `abstract IGenericResult Read(PipelineComponentConfiguration component, StageMember setting, JsonElement value, IReadOnlyDictionary<string, Guid> transformationIds)`
- now: `abstract IGenericResult Read(PipelineComponentConfiguration component, StageMember setting, JsonElement value, IReadOnlyDictionary<string, Guid> transformationIds, ILogger logger)`
**SplitOutputsSettingReader** (`Fdw.Services.Pipelines.Endpoints`)
- was: `override IGenericResult Read(PipelineComponentConfiguration component, StageMember setting, JsonElement value, IReadOnlyDictionary<string, Guid> transformationIds)`
- now: `override IGenericResult Read(PipelineComponentConfiguration component, StageMember setting, JsonElement value, IReadOnlyDictionary<string, Guid> transformationIds, ILogger logger)`
**ValueSourcesSettingReader** (`Fdw.Services.Pipelines.Endpoints`)
- was: `override IGenericResult Read(PipelineComponentConfiguration component, StageMember setting, JsonElement value, IReadOnlyDictionary<string, Guid> transformationIds)`
- now: `override IGenericResult Read(PipelineComponentConfiguration component, StageMember setting, JsonElement value, IReadOnlyDictionary<string, Guid> transformationIds, ILogger logger)`
**WebhookBodyMapper** (`Fdw.Services.Pipelines.Endpoints`)
- was: `static IGenericResult<IReadOnlyList<KeyValuePair<string, string>>> Map(string body, IEnumerable<WebhookTriggerParameterMapConfiguration> maps)`
- now: `static IGenericResult<IReadOnlyList<KeyValuePair<string, string>>> Map(string body, IEnumerable<WebhookTriggerParameterMapConfiguration> maps, ILogger logger)`
**WebhookPayloadReader** (`Fdw.Services.Pipelines.Endpoints`)
- was: `static IGenericResult<WebhookTriggerConfiguration> Read(WebhookPayload payload, Guid id, IPipelineImplementationConfiguration pipeline, IReadOnlyList<string> roles, WebhookSecretHash secret)`
- now: `static IGenericResult<WebhookTriggerConfiguration> Read(WebhookPayload payload, Guid id, IPipelineImplementationConfiguration pipeline, IReadOnlyList<string> roles, WebhookSecretHash secret, ILogger logger)`

## Fdw.Services.Quality

### Member signature changed (1)

**QualityMeasureInput** (`Fdw.Services.Quality.Evaluations`)
- was: `QualityMeasureInput(string EvaluationName, IReadOnlyDictionary<string, object?> Parameters, IReadOnlyList<IReadOnlyDictionary<string, object?>> Rows, TimeSpan RegexTimeout)`
- now: `QualityMeasureInput(string EvaluationName, IReadOnlyDictionary<string, object?> Parameters, IReadOnlyList<IReadOnlyDictionary<string, object?>> Rows, TimeSpan RegexTimeout, ILogger Logger)`

## Fdw.Services.Scheduling.Abstractions

### Member signature changed (6)

**CronStoredTriggerCheck** (`Fdw.Services.Scheduling.Abstractions.OptionTypes`)
- was: `override IGenericResult Check(IReadOnlyDictionary<string, object> configuration)`
- now: `override IGenericResult Check(IReadOnlyDictionary<string, object> configuration, ILogger logger)`
**IStoredTriggerCheck** (`Fdw.Services.Scheduling.Abstractions.OptionTypes`)
- was: `IGenericResult Check(IReadOnlyDictionary<string, object> configuration)`
- now: `IGenericResult Check(IReadOnlyDictionary<string, object> configuration, ILogger logger)`
**IntervalStoredTriggerCheck** (`Fdw.Services.Scheduling.Abstractions.OptionTypes`)
- was: `override IGenericResult Check(IReadOnlyDictionary<string, object> configuration)`
- now: `override IGenericResult Check(IReadOnlyDictionary<string, object> configuration, ILogger logger)`
**ManualStoredTriggerCheck** (`Fdw.Services.Scheduling.Abstractions.OptionTypes`)
- was: `override IGenericResult Check(IReadOnlyDictionary<string, object> configuration)`
- now: `override IGenericResult Check(IReadOnlyDictionary<string, object> configuration, ILogger logger)`
**OnceStoredTriggerCheck** (`Fdw.Services.Scheduling.Abstractions.OptionTypes`)
- was: `override IGenericResult Check(IReadOnlyDictionary<string, object> configuration)`
- now: `override IGenericResult Check(IReadOnlyDictionary<string, object> configuration, ILogger logger)`
**StoredTriggerCheckBase** (`Fdw.Services.Scheduling.Abstractions.OptionTypes`)
- was: `abstract IGenericResult Check(IReadOnlyDictionary<string, object> configuration)`
- now: `abstract IGenericResult Check(IReadOnlyDictionary<string, object> configuration, ILogger logger)`

## Fdw.Services.Scheduling.Endpoints

### Member signature changed (1)

**ListSchedulesEndpointBase** (`Fdw.Services.Scheduling.Endpoints`)
- was: `override IGenericResult<PaginatedListRequest> ResolvePaging(ListSchedulesRequest request)`
- now: `override Task<IGenericResult<PaginatedListRequest>> ResolvePaging(ListSchedulesRequest request, CancellationToken cancellationToken = default)`

## Fdw.Services.SecretManagers

### Member signature changed (2)

**SecretManagerCommandHandlerBase`2** (`Fdw.Services.SecretManagers.Handlers`)
- was: `override IGenericResult Validate(ISecretManagerCommand command)`
- now: `override IGenericResult Validate(ISecretManagerCommand command, ILogger logger)`
**SecretManagerCommandHandlerBase`2** (`Fdw.Services.SecretManagers.Handlers`)
- was: `virtual IGenericResult ValidateTypedCommand(TCommand command)`
- now: `virtual IGenericResult ValidateTypedCommand(TCommand command, ILogger logger)`

## Fdw.Services.SecretManagers.Abstractions

### Member signature changed (2)

**ISecretManagerCommandHandler** (`Fdw.Services.SecretManagers.Abstractions.Handlers`)
- was: `IGenericResult Validate(ISecretManagerCommand command)`
- now: `IGenericResult Validate(ISecretManagerCommand command, ILogger logger)`
**SecretManagerCommandHandlerBase** (`Fdw.Services.SecretManagers.Abstractions.Handlers`)
- was: `abstract IGenericResult Validate(ISecretManagerCommand command)`
- now: `abstract IGenericResult Validate(ISecretManagerCommand command, ILogger logger)`

## Fdw.Services.Settings

### Member signature changed (3)

**CrossTenantChangePolicy** (`Fdw.Services.Settings`)
- was: `IGenericResult Permit(string changeName, Guid ownerTenantId, Guid? actorTenantId)`
- now: `Task<IGenericResult> Permit(string changeName, Guid ownerTenantId, Guid? actorTenantId, CancellationToken cancellationToken = default)`
**WorkspaceFoundingPolicy** (`Fdw.Services.Settings`)
- was: `IGenericResult<bool> FoundingMakesDefaultWorkspace()`
- now: `Task<IGenericResult<bool>> FoundingMakesDefaultWorkspace(CancellationToken cancellationToken = default)`
**ServerSettingConfigurationProvider** (`Fdw.Services.Settings`)
- was: `IGenericResult AdmitsRemoval(Guid id)`
- now: `IGenericResult AdmitsRemoval(Guid id, string name)` (FDW-9293)

## Fdw.Services.Users.Endpoints

### Member signature changed (1)

**UserRouteTarget** (`Fdw.Services.Users.Endpoints`)
- was: `static Task<IGenericResult<IUserImplementationConfiguration>> Resolve(IUserConfigurationProvider provider, ClaimsPrincipal caller, string idOrName, CancellationToken ct)`
- now: `static Task<IGenericResult<IUserImplementationConfiguration>> Resolve(IUserConfigurationProvider provider, ClaimsPrincipal caller, string idOrName, ILogger logger, CancellationToken ct)`

## Fdw.Services.Workspaces

### Type removed (5)

**WorkspaceImplementationConfiguration** (`Fdw.Services.Workspaces`)
- was: `partial class WorkspaceImplementationConfiguration`
- removed in `29111cc013` (FDW-9443; "A workspace is a service type with two implementations, DataWorkspace and DataDevelopmentWorkspace (FDW-9443)")
- why it stays removed: a workspace is a service type with two implementations, DataWorkspace and DataDevelopmentWorkspace, each with its own record and table (FDW-9443), so the one 1.8.0 workspace record and what was written for it have nothing left to describe; DataWorkspaceConfiguration is the record the 1.8.0 one became, and a caller states the implementation it means instead
**IWorkspaceImplementationConfigurationProvider** (`Fdw.Services.Workspaces`)
- was: `interface IWorkspaceImplementationConfigurationProvider`
- removed in `29111cc013` (FDW-9443; "A workspace is a service type with two implementations, DataWorkspace and DataDevelopmentWorkspace (FDW-9443)")
- why it stays removed: a workspace is a service type with two implementations, DataWorkspace and DataDevelopmentWorkspace, each with its own record and table (FDW-9443), so the one 1.8.0 workspace record and what was written for it have nothing left to describe; DataWorkspaceConfiguration is the record the 1.8.0 one became, and a caller states the implementation it means instead
**WorkspaceConfigurationNoValidation** (`Fdw.Services.Workspaces`)
- was: `sealed class WorkspaceConfigurationNoValidation`
- removed in `29111cc013` (FDW-9443; "A workspace is a service type with two implementations, DataWorkspace and DataDevelopmentWorkspace (FDW-9443)")
- why it stays removed: a workspace is a service type with two implementations, DataWorkspace and DataDevelopmentWorkspace, each with its own record and table (FDW-9443), so the one 1.8.0 workspace record and what was written for it have nothing left to describe; DataWorkspaceConfiguration is the record the 1.8.0 one became, and a caller states the implementation it means instead
**WorkspaceConfigurationCommand** (`Fdw.Services.Workspaces.Commands`)
- was: `sealed class WorkspaceConfigurationCommand`
- removed in `29111cc013` (FDW-9443; "A workspace is a service type with two implementations, DataWorkspace and DataDevelopmentWorkspace (FDW-9443)")
- why it stays removed: a workspace is a service type with two implementations, DataWorkspace and DataDevelopmentWorkspace, each with its own record and table (FDW-9443), so the one 1.8.0 workspace record and what was written for it have nothing left to describe; DataWorkspaceConfiguration is the record the 1.8.0 one became, and a caller states the implementation it means instead
**WorkspaceImplementationConfigurationProvider** (`Fdw.Services.Workspaces`)
- was: `sealed class WorkspaceImplementationConfigurationProvider`
- removed in `29111cc013` (FDW-9443; "A workspace is a service type with two implementations, DataWorkspace and DataDevelopmentWorkspace (FDW-9443)")
- why it stays removed: a workspace is a service type with two implementations, DataWorkspace and DataDevelopmentWorkspace, each with its own record and table (FDW-9443), so the one 1.8.0 workspace record and what was written for it have nothing left to describe; DataWorkspaceConfiguration is the record the 1.8.0 one became, and a caller states the implementation it means instead; the provider is now the generic WorkspaceImplementationConfigurationProvider<TConfiguration>, one per implementation, and a 1.8.0 name cannot stay beside it because a class of the same name with another arity is a different type

### Member removed (2)

**INoteImplementationConfiguration** (`Fdw.Services.Workspaces`)
- was: `Guid? PromotedToRequestId { get set }`
- now: removed
**NoteImplementationConfiguration** (`Fdw.Services.Workspaces`)
- was: `Guid? PromotedToRequestId { get set }`
- now: removed

## Fdw.Services.Workspaces.Endpoints

### Base type or interface removed (1)

**ListWorkspaceNotesEndpointBase** (`Fdw.Services.Workspaces.Endpoints`)
- was: derived from `CrudGetEndpointBase<WorkspaceNameRequest, WorkspaceNoteListResponse>`
- now: derives from `CrudGetEndpointBase<ListWorkspaceNotesRequest, WorkspaceNoteListResponse>` (no path to the old one)

### Member removed (4)

**CreateWorkspaceNoteEndpointBase** (`Fdw.Services.Workspaces.Endpoints`)
- was: `Task<string?> ResolveSubjectLabel(string subjectKind, Guid subjectId, CancellationToken ct)`
- now: removed
**ListWorkspaceNotesEndpointBase** (`Fdw.Services.Workspaces.Endpoints`)
- was: `Task<List<WorkspaceNoteResponse>> ToResponses(IReadOnlyList<INoteImplementationConfiguration> notes, CancellationToken ct)`
- now: removed
**ListWorkspaceNotesEndpointBase** (`Fdw.Services.Workspaces.Endpoints`)
- was: `Task<string?> ResolveSubjectLabel(string subjectKind, Guid subjectId, CancellationToken ct)`
- now: removed
**WorkspaceNoteResponse** (`Fdw.Services.Workspaces.Endpoints`)
- was: `Guid? PromotedToRequestId { get set }`
- now: removed

### Member signature changed (2)

**ListWorkspaceNotesEndpointBase** (`Fdw.Services.Workspaces.Endpoints`)
- was: `override Task<IGenericResult<WorkspaceNoteListResponse?>> FindByIdentifier(WorkspaceNameRequest request, CancellationToken ct)`
- now: `override Task<IGenericResult<WorkspaceNoteListResponse?>> FindByIdentifier(ListWorkspaceNotesRequest request, CancellationToken ct)`
**ListWorkspaceNotesEndpointBase** (`Fdw.Services.Workspaces.Endpoints`)
- was: `override string GetResourceIdentifier(WorkspaceNameRequest request)`
- now: `override string GetResourceIdentifier(ListWorkspaceNotesRequest request)`

## Fdw.Sql.Commands.Abstractions

### Member signature changed (3)

**ISqlCommandTranslator** (`Fdw.Sql.Commands.Abstractions`)
- was: `Task<IGenericResult<ISqlCommandResult>> Execute(ISqlCommand command, ISqlWorkspace workspace, CancellationToken cancellationToken = default)`
- now: `Task<IGenericResult<ISqlCommandResult>> Execute(ISqlCommand command, ISqlWorkspace workspace, ILogger logger, CancellationToken cancellationToken = default)`
**SqlCommandTranslatorBase** (`Fdw.Sql.Commands.Abstractions`)
- was: `abstract Task<IGenericResult<ISqlCommandResult>> Execute(ISqlCommand command, ISqlWorkspace workspace, CancellationToken cancellationToken = default)`
- now: `abstract Task<IGenericResult<ISqlCommandResult>> Execute(ISqlCommand command, ISqlWorkspace workspace, ILogger logger, CancellationToken cancellationToken = default)`
**SqlCommandTranslatorBase`2** (`Fdw.Sql.Commands.Abstractions`)
- was: `override Task<IGenericResult<ISqlCommandResult>> Execute(ISqlCommand command, ISqlWorkspace workspace, CancellationToken cancellationToken = default)`
- now: `override Task<IGenericResult<ISqlCommandResult>> Execute(ISqlCommand command, ISqlWorkspace workspace, ILogger logger, CancellationToken cancellationToken = default)`

## Fdw.Sql.Workspace

### Member removed (1)

**NullSqlWorkspace** (`Fdw.Sql.Workspace`)
- was: `static readonly NullSqlWorkspace Instance`
- now: removed

## Fdw.Web.Analytics.Clients

### Member signature changed (1)

**HttpHealthMonitorProvider** (`Fdw.Web.Analytics.Clients`)
- was: `HttpHealthMonitorProvider(IHttpHealthMonitorFactory factory)`
- now: `HttpHealthMonitorProvider(IHttpHealthMonitorFactory factory, ILogger<HttpHealthMonitorProvider>? logger = null)`

## Fdw.Web.RestEndpoints

### Member signature changed (1)

**CrudListEndpointBase`2** (`Fdw.Web.RestEndpoints.Crud`)
- was: `virtual IGenericResult<PaginatedListRequest> ResolvePaging(TListRequest request)`
- now: `virtual Task<IGenericResult<PaginatedListRequest>> ResolvePaging(TListRequest request, CancellationToken cancellationToken = default)`

## Fdw.WebMcp.Hosting

### Member signature changed (1)

**WebMcpHostSettingsReader** (`Fdw.WebMcp.Hosting`)
- was: `WebMcpHostSettingsReader(IWebMcpConfigurationProvider configurations, ISecretManagerProvider secretManagers, IEffectiveSettingsProvider settingsProvider, ILogger<WebMcpHostSettingsReader>? logger = null)`
- now: `WebMcpHostSettingsReader(IWebMcpConfigurationProvider configurations, ISecretManagerProvider secretManagers, IAuthenticationContextAccessor authenticationContext, IEffectiveSettingsProvider settingsProvider, ILogger<WebMcpHostSettingsReader>? logger = null)` (FDW-9246)

## Fdw.Workspace.Roslyn

### Member removed (1)

**NullRoslynWorkspace** (`Fdw.Workspace.Roslyn`)
- was: `static NullRoslynWorkspace Instance { get }`
- now: removed

### Member signature changed (1)

**RoslynWorkspace** (`Fdw.Workspace.Roslyn`)
- was: `RoslynWorkspace(Solution initialSolution)`
- now: `RoslynWorkspace(Solution initialSolution, ILogger? logger = null)`

# Changes that are neither a logger nor an awaited-member change: the holder should try to keep the 1.8.0 form as an overload (47 entries)

- Fdw.Data.Abstractions / **IContainerSchema** (member signature changed): was `IReadOnlyList<IField> GetReturnedFields(bool includeMetadata, bool includeDescriptions, bool includeKeys)` -> now `IReadOnlyList<IField> GetReturnedFields(bool includeMetadata, bool includeDescriptions, bool includeKeys, bool includePrivileged)` Changed in `3645889277` (FDW-8718; "FDW-8718: Privileged datum type, IncludePrivileged and the permission that admits a privil").
- Fdw.Documents.Records.Abstractions / **IReminderEntry** (member changed): was `Guid RequirementId { get }` -> now `Guid? RequirementId { get }` Changed in `523d9676e6` (no item in the commit subject; "Document records hold what a document library keeps: requirement status, due date, rule an").
- Fdw.Documents.Records.Abstractions / **IReminderEntry** (member removed): was `string Recipient { get }` -> removed Changed in `523d9676e6` (no item in the commit subject; "Document records hold what a document library keeps: requirement status, due date, rule an").
- Fdw.Operations / **EscalationService** (member signature changed): was `EscalationService(IEscalationConfigurationProvider provider, ILoggerFactory loggerFactory)` -> now `EscalationService(IEscalationConfigurationProvider provider, IOutboundAddressPolicy outboundAddresses, IRecipientDomainPolicy recipientDomains, ILoggerFactory loggerFactory)` Changed in `3ce0b9f3c9` (FDW-9245; "FDW-9245: an escalation policy sends only to recipients the platform administrator allows").
- Fdw.Schema.Abstractions / **DatumTypeBase** (member signature changed): was `virtual bool IsReturned(bool includeMetadata, bool includeDescriptions, bool includeKeys)` -> now `virtual bool IsReturned(bool includeMetadata, bool includeDescriptions, bool includeKeys, bool includePrivileged)` Changed in `3645889277` (FDW-8718; "FDW-8718: Privileged datum type, IncludePrivileged and the permission that admits a privil").
- Fdw.Schema.Abstractions / **DbKeyDatumType** (member signature changed): was `override bool IsReturned(bool includeMetadata, bool includeDescriptions, bool includeKeys)` -> now `override bool IsReturned(bool includeMetadata, bool includeDescriptions, bool includeKeys, bool includePrivileged)` Changed in `3645889277` (FDW-8718; "FDW-8718: Privileged datum type, IncludePrivileged and the permission that admits a privil").
- Fdw.Schema.Abstractions / **DescriptiveDatumType** (member signature changed): was `override bool IsReturned(bool includeMetadata, bool includeDescriptions, bool includeKeys)` -> now `override bool IsReturned(bool includeMetadata, bool includeDescriptions, bool includeKeys, bool includePrivileged)` Changed in `3645889277` (FDW-8718; "FDW-8718: Privileged datum type, IncludePrivileged and the permission that admits a privil").
- Fdw.Schema.Abstractions / **IDatumType** (member signature changed): was `bool IsReturned(bool includeMetadata, bool includeDescriptions, bool includeKeys)` -> now `bool IsReturned(bool includeMetadata, bool includeDescriptions, bool includeKeys, bool includePrivileged)` Changed in `3645889277` (FDW-8718; "FDW-8718: Privileged datum type, IncludePrivileged and the permission that admits a privil").
- Fdw.Schema.Abstractions / **MetadataDatumType** (member signature changed): was `override bool IsReturned(bool includeMetadata, bool includeDescriptions, bool includeKeys)` -> now `override bool IsReturned(bool includeMetadata, bool includeDescriptions, bool includeKeys, bool includePrivileged)` Changed in `3645889277` (FDW-8718; "FDW-8718: Privileged datum type, IncludePrivileged and the permission that admits a privil").
- Fdw.Security.Encryption / **AesGcmEncryptionCommandExecutor** (member signature changed): was `AesGcmEncryptionCommandExecutor(ISecretManagerProvider secrets, TimeSpan cacheLifetime, ILogger<AesGcmEncryptionCommandExecutor>? logger = null)` -> now `AesGcmEncryptionCommandExecutor(ISecretManagerProvider secrets, IAuthenticationContextAccessor authenticationContext, TimeSpan cacheLifetime, ILogger<AesGcmEncryptionCommandExecutor>? logger = null)` Changed in `e177fbec98` (FDW-9246; "FDW-9246: a stored secret manager reference is looked up in the platform's scope").
- Fdw.Services / **IConfigurationWriteGate`1** (member signature changed): was `IGenericResult AdmitsRemoval(Guid id)` -> now `IGenericResult AdmitsRemoval(Guid id, string name)`
- Fdw.Services.Abstractions / **NullServiceFactory** (member removed): was `static NullServiceFactory Instance { get }` -> removed Changed in `daa956320f` (FDW-9079; "FDW-9079: service factory and provider bases write their refusals under their own code"). Why it stays: a shared static instance has no caller to give it a logger, and a refusal must write its one line to a logger the caller holds; construct one with the logger instead (fdw181-signin-lines, FDW-9079).
- Fdw.Services.Agents / **AgentActionService** (member signature changed): was `AgentActionService(IConfigurationGatewayProvider configurationGateways, ILogger<AgentActionService>? logger)` -> now `AgentActionService(IConfigurationGatewayProvider configurationGateways, IAuthenticationContextAccessor authContext, IExecutionTenantScopes scopes, ILogger<AgentActionService>? logger)` Changed in `4194ee4c9f` (FDW-9247; "FDW-9247: agent actions are answered in the tenants the caller reaches").
- Fdw.Services.Calculations.Abstractions / **CalculationNodeBase** (member signature changed): was `static IGenericResult Invalid(CalculationNode node, string reason)` -> now `static IGenericResult Invalid(CalculationNode node, ICalculationScope scope, string reason)` Changed in `328b1a35a3` (FDW-9012; "FDW-9012: calculation, set and stored-formula failures write their log line under their ow"). Why it stays: a protected static member of a base that only subclasses call; the scope it now takes carries the logger the refusal writes to, and 1.8.0 had no scope to take one from (fdw181-signin-lines, FDW-9012).
- Fdw.Services.Connections.Endpoints / **ConnectionCredentialSecretName** (type moved): was `public static class ConnectionCredentialSecretName in namespace Fdw.Services.Connections.Endpoints (assembly Fdw.Services.Connections.Endpoints)` -> now `public static class ConnectionCredentialSecretName in namespace Fdw.Services.Connections (assembly Fdw.Services.Connections)` Changed in `7b10d2d2e4` (FDW-9302; "FDW-9302: a stored connection that names a secret the platform did not mint is opened only when an administrator stated it").
- Fdw.Services.Data / **DataStoreConfigurationProvider** (member changed): was `Task<IGenericResult<Guid>> TenantOf(Guid storeId, CancellationToken cancellationToken = default)` -> now `override Task<IGenericResult<Guid>> TenantOf(Guid id, CancellationToken cancellationToken = default)` Changed in `b1077c19e7` (FDW-8979; "FDW-8979: the cited read states a member's tenant; link target failures are coded (FDW 1.8").
- Fdw.Services.Data / **IDataStoreConfigurationProvider** (parameter renamed): was `Task<IGenericResult<Guid>> TenantOf(Guid storeId, CancellationToken cancellationToken = default)` -> now `Task<IGenericResult<Guid>> TenantOf(Guid id, CancellationToken cancellationToken = default)` Changed in `57db6e9f23` (FDW-8785; "FDW-8785, FDW-8983, FDW-8979: r838's analyzer errors in Fdw.Services.Data").
- Fdw.Services.Etl / **PipelineRunClaiming** (member signature changed): was `PipelineRunClaiming(IPipelineConfigurationProvider pipelines, IEffectiveSettingsProvider settings, IPipelineRunClaimService claims, PipelineRunClaimSettings claimSettings, IHostEnvironment environment, ISlotRole slot, TimeProvider clock, IDataSetConfigurationProvider? dataSets = null, IDataStoreProvider? dataStores = null, ILogger<PipelineRunClaiming>? logger = null, PipelineRunScheduler? scheduler = null)` -> now `PipelineRunClaiming(IPipelineConfigurationProvider pipelines, IEffectiveSettingsProvider settings, IPipelineRunClaimService claims, PipelineRunClaimSettings claimSettings, IHostEnvironment environment, ISlotRole slot, TimeProvider clock, ILogger<PipelineRunClaiming>? logger = null, PipelineRunScheduler? scheduler = null)` Changed in `6a2958bb81` (FDW-9066; "pipelines: nothing a run writes decides whether it starts or waits (FDW-9066)"). Why it stays: the write-key claim model is retired (nothing a run writes decides whether it starts or waits), so nothing reads or writes a write key; the parameters that went served write-key resolution only, so a 1.8.0 overload would carry dead parameters and DI would pick it over the new constructor (fdw181-pack-run, FDW-9066).
- Fdw.Services.Etl / **PipelineRunClaim** (member signature changed): was `PipelineRunClaim(PipelineRunIdentity Run, IReadOnlySet<string> WriteKeys, int ServerLimit, int TenantLimit, PipelineRunCap? Cap)` -> now `PipelineRunClaim(PipelineRunIdentity Run, int ServerLimit, int TenantLimit, PipelineRunCap? Cap)` Changed in `6a2958bb81` (FDW-9066; "pipelines: nothing a run writes decides whether it starts or waits (FDW-9066)"). Why it stays: the write-key claim model is retired (nothing a run writes decides whether it starts or waits), so nothing reads or writes a write key; the parameters that went served write-key resolution only, so a 1.8.0 overload would carry dead parameters and DI would pick it over the new constructor (fdw181-pack-run, FDW-9066).
- Fdw.Services.Etl / **PipelineRunClaims** (member signature changed): was `static Task<IGenericResult<PipelineRunClaim>> For(PipelineExecutionRequest request, IPipelineImplementationConfiguration? configuration, LoadTargetResolver targets, PipelineRunLimitValues limits, ILogger logger, CancellationToken cancellationToken = default)` -> now `static IGenericResult<PipelineRunClaim> For(PipelineExecutionRequest request, IPipelineImplementationConfiguration? configuration, PipelineRunLimitValues limits, ILogger logger)` Changed in `6a2958bb81` (FDW-9066; "pipelines: nothing a run writes decides whether it starts or waits (FDW-9066)"). Why it stays: the write-key claim model is retired (nothing a run writes decides whether it starts or waits), so nothing reads or writes a write key; the parameters that went served write-key resolution only, so a 1.8.0 overload would carry dead parameters and DI would pick it over the new constructor (fdw181-pack-run, FDW-9066).
- Fdw.Services.Etl / **PipelineRunClaimKeys** (member removed): was `static IGenericResult<PipelineRunClaimKey> Write(string connection, string path, string container, ILogger logger)` -> removed Changed in `6a2958bb81` (FDW-9066; "pipelines: nothing a run writes decides whether it starts or waits (FDW-9066)"). Why it stays: the write-key claim model is retired (nothing a run writes decides whether it starts or waits), so nothing reads or writes a write key; the parameters that went served write-key resolution only, so a 1.8.0 overload would carry dead parameters and DI would pick it over the new constructor (fdw181-pack-run, FDW-9066).
- Fdw.Services.Etl / **PipelineRunClaimKeys** (member removed): was `static IGenericResult<PipelineRunClaimKey> WriteOf(string key, ILogger logger)` -> removed Changed in `6a2958bb81` (FDW-9066; "pipelines: nothing a run writes decides whether it starts or waits (FDW-9066)"). Why it stays: the write-key claim model is retired (nothing a run writes decides whether it starts or waits), so nothing reads or writes a write key; the parameters that went served write-key resolution only, so a 1.8.0 overload would carry dead parameters and DI would pick it over the new constructor (fdw181-pack-run, FDW-9066).
- Fdw.Services.Etl / **PipelineRunClaimSettings** (member removed): was `static IEnumerable<IGenericMessage> Gaps(IServiceProvider services, ILogger logger)` -> removed Changed in `ec26116e5b` (FDW-9102; "FDW-9102: the claim settings are read when the host starts, by a hosted service"). Why it stays: it judged the settings at Initialize by reading them synchronously, which the awaited read replaces; the holder now judges the same four settings once at start with the same refusal (PIPELINERUNCLAIM-60860), so keeping it would be a second judge (fdw181-metadata-tenant, FDW-9102; the 1.8.0 synchronous Read stays).
- Fdw.Services.Etl / **PipelineRunClaim** (member removed): was `IReadOnlySet<string> WriteKeys { get init }` -> removed Changed in `6a2958bb81` (FDW-9066; "pipelines: nothing a run writes decides whether it starts or waits (FDW-9066)"). Why it stays: the write-key claim model is retired (nothing a run writes decides whether it starts or waits), so nothing reads or writes a write key; the parameters that went served write-key resolution only, so a 1.8.0 overload would carry dead parameters and DI would pick it over the new constructor (fdw181-pack-run, FDW-9066).
- Fdw.Services.Etl / **PipelineRunClaim** (member removed): was `static PipelineRunClaim Writing(PipelineRunIdentity run, IEnumerable<string> writeKeys, PipelineRunLimitValues limits, PipelineRunCap? cap)` -> removed Changed in `6a2958bb81` (FDW-9066; "pipelines: nothing a run writes decides whether it starts or waits (FDW-9066)"). Why it stays: the write-key claim model is retired (nothing a run writes decides whether it starts or waits), so nothing reads or writes a write key; the parameters that went served write-key resolution only, so a 1.8.0 overload would carry dead parameters and DI would pick it over the new constructor (fdw181-pack-run, FDW-9066).
- Fdw.Services.Etl / **PipelineRunSchedulerLog** (member removed): was `static IGenericMessage WriteTargetUnresolved(ILogger logger, string pipelineName, string kind, string name)` -> removed Changed in `6a2958bb81` (FDW-9066; "pipelines: nothing a run writes decides whether it starts or waits (FDW-9066)"). Why it stays: the write-key claim model is retired (nothing a run writes decides whether it starts or waits), so nothing reads or writes a write key; the parameters that went served write-key resolution only, so a 1.8.0 overload would carry dead parameters and DI would pick it over the new constructor (fdw181-pack-run, FDW-9066).
- Fdw.Services.Etl / **PipelineRunClaimLog** (member removed): was `static IGenericMessage WriteKeyPartMissing(ILogger logger, string part)` -> removed Changed in `6a2958bb81` (FDW-9066; "pipelines: nothing a run writes decides whether it starts or waits (FDW-9066)"). Why it stays: the write-key claim model is retired (nothing a run writes decides whether it starts or waits), so nothing reads or writes a write key; the parameters that went served write-key resolution only, so a 1.8.0 overload would carry dead parameters and DI would pick it over the new constructor (fdw181-pack-run, FDW-9066).
- Fdw.Services.Identity / **IdentityTokenCache** (member signature changed): was `Task<IGenericResult<IssuedIdentityToken>> GetOrAcquire(string configurationName, IdentityTokenRequest request, Func<CancellationToken, Task<IGenericResult<IssuedIdentityToken>>> acquire, CancellationToken cancellationToken = default)` -> now `Task<IGenericResult<IssuedIdentityToken>> GetOrAcquire(IdentityTokenKey key, Func<CancellationToken, Task<IGenericResult<IssuedIdentityToken>>> acquire, CancellationToken cancellationToken = default)` Changed in `d3f737b2b9` (FDW-9304; "FDW-9304: a token the identity cache holds belongs to the identity row it was issued for, not to a name").
- Fdw.Services.Identity / **IdentityTokenCache** (member signature changed): was `void Invalidate(string configurationName, IdentityTokenRequest request)` -> now `void Invalidate(IdentityTokenKey key)` Changed in `d3f737b2b9` (FDW-9304; "FDW-9304: a token the identity cache holds belongs to the identity row it was issued for, not to a name").
- Fdw.Services.Identity.Abstractions / **IIdentityTokenCache** (member signature changed): was `Task<IGenericResult<IssuedIdentityToken>> GetOrAcquire(string configurationName, IdentityTokenRequest request, Func<CancellationToken, Task<IGenericResult<IssuedIdentityToken>>> acquire, CancellationToken cancellationToken = default)` -> now `Task<IGenericResult<IssuedIdentityToken>> GetOrAcquire(IdentityTokenKey key, Func<CancellationToken, Task<IGenericResult<IssuedIdentityToken>>> acquire, CancellationToken cancellationToken = default)` Changed in `d3f737b2b9` (FDW-9304; "FDW-9304: a token the identity cache holds belongs to the identity row it was issued for, not to a name").
- Fdw.Services.Identity.Abstractions / **IIdentityTokenCache** (member signature changed): was `void Invalidate(string configurationName, IdentityTokenRequest request)` -> now `void Invalidate(IdentityTokenKey key)` Changed in `d3f737b2b9` (FDW-9304; "FDW-9304: a token the identity cache holds belongs to the identity row it was issued for, not to a name").
- Fdw.Services.Identity.ClientCredentials / **ClientCredentialsIdentityService** (member signature changed): was `ClientCredentialsIdentityService(ILogger<ClientCredentialsIdentityService>? logger, ClientCredentialsConfiguration configuration, OAuth2TokenEndpointClient tokenEndpoint, ISecretManagerProvider secretManagers)` -> now `ClientCredentialsIdentityService(ILogger<ClientCredentialsIdentityService>? logger, ClientCredentialsConfiguration configuration, OAuth2TokenEndpointClient tokenEndpoint, ISecretManagerProvider secretManagers, IAuthenticationContextAccessor authenticationContext)` Changed in `e177fbec98` (FDW-9246; "FDW-9246: a stored secret manager reference is looked up in the platform's scope").
- Fdw.Services.Identity.Endpoints / **CreateIdentityEndpointBase<TConfig, TRequest>** (type declaration changed): was `abstract class CreateIdentityEndpointBase<TConfig, TRequest> where TConfig : class, IIdentityServiceImplementationConfiguration where TRequest : CreateIdentityRequest, new()` -> now `abstract class CreateIdentityEndpointBase<TConfig, TRequest> where TConfig : class, IIdentityServiceImplementationConfiguration, IIdentityTokenAddress, ISecretReference where TRequest : CreateIdentityRequest, new()` Changed in FDW-9223, FDW-9226.
- Fdw.Services.Messaging / **AccessRequestService** (member signature changed): was `AccessRequestService(ILogger<AccessRequestService> logger, IDataGatewayProvider dataGateways, IMessagingConfigurationProvider messaging, IMessageService messageService)` -> now `AccessRequestService(ILogger<AccessRequestService> logger, IDataGatewayProvider dataGateways, IMessagingConfigurationProvider messaging, IMessageService messageService, IAuthenticationContextAccessor authContext, IExecutionTenantScopes scopes)` Changed in `92f4cdede0` (FDW-9215; "FDW-9215: the pending access requests and a message read by id carry the caller's tenant and recipient").
- Fdw.Services.Messaging / **MessageService** (member signature changed): was `MessageService(ILogger<MessageService> logger, IDataGatewayProvider dataGateways, IMessagingConfigurationProvider messaging, IHubContext<MessageHub, IMessageHubClient> hubContext, IAuthenticationContextAccessor authContext)` -> now `MessageService(ILogger<MessageService> logger, IDataGatewayProvider dataGateways, IMessagingConfigurationProvider messaging, IHubContext<MessageHub, IMessageHubClient> hubContext, IAuthenticationContextAccessor authContext, IExecutionTenantScopes scopes)` Changed in `92f4cdede0` (FDW-9215; "FDW-9215: the pending access requests and a message read by id carry the caller's tenant and recipient").
- Fdw.Services.Settings / **ServerSettingConfigurationProvider** (member signature changed): was `IGenericResult AdmitsRemoval(Guid id)` -> now `IGenericResult AdmitsRemoval(Guid id, string name)` Changed in FDW-9293.
- Fdw.Services.Workspaces / **INoteImplementationConfiguration** (member removed): was `Guid? PromotedToRequestId { get set }` -> removed Changed in `1bc40a58c0` (FDW-8978; "FDW-8978: a workspace's notes are a discussion (kinds, replies, answered state, checked su").
- Fdw.Services.Workspaces / **NoteImplementationConfiguration** (member removed): was `Guid? PromotedToRequestId { get set }` -> removed Changed in `1bc40a58c0` (FDW-8978; "FDW-8978: a workspace's notes are a discussion (kinds, replies, answered state, checked su").
- Fdw.Services.Workspaces.Endpoints / **ListWorkspaceNotesEndpointBase** (member signature changed): was `override string GetResourceIdentifier(WorkspaceNameRequest request)` -> now `override string GetResourceIdentifier(ListWorkspaceNotesRequest request)` Changed in `1bc40a58c0` (FDW-8978; "FDW-8978: a workspace's notes are a discussion (kinds, replies, answered state, checked su").
- Fdw.Services.Workspaces.Endpoints / **ListWorkspaceNotesEndpointBase** (member signature changed): was `override Task<IGenericResult<WorkspaceNoteListResponse?>> FindByIdentifier(WorkspaceNameRequest request, CancellationToken ct)` -> now `override Task<IGenericResult<WorkspaceNoteListResponse?>> FindByIdentifier(ListWorkspaceNotesRequest request, CancellationToken ct)` Changed in `1bc40a58c0` (FDW-8978; "FDW-8978: a workspace's notes are a discussion (kinds, replies, answered state, checked su").
- Fdw.Services.Workspaces.Endpoints / **CreateWorkspaceNoteEndpointBase** (member removed): was `Task<string?> ResolveSubjectLabel(string subjectKind, Guid subjectId, CancellationToken ct)` -> removed Changed in `1bc40a58c0` (FDW-8978; "FDW-8978: a workspace's notes are a discussion (kinds, replies, answered state, checked su"). Why it stays: the feature retires the two literals it chose a label by; a label is now stated by the package that owns the kind through IWorkspaceSubjectLabelSource (fdw181-metadata-tenant, FDW-8978).
- Fdw.Services.Workspaces.Endpoints / **ListWorkspaceNotesEndpointBase** (member removed): was `Task<List<WorkspaceNoteResponse>> ToResponses(IReadOnlyList<INoteImplementationConfiguration> notes, CancellationToken ct)` -> removed Changed in `1bc40a58c0` (FDW-8978; "FDW-8978: a workspace's notes are a discussion (kinds, replies, answered state, checked su"). Why it stays: ResolveSubjectLabel: the feature retires the two literals it chose a label by, a label is now stated by the package that owns the kind through IWorkspaceSubjectLabelSource; ToResponses: WorkspaceNoteProjector, shared by the create, list and answer routes, replaces it, and it can fail with a coded result, which Task<List<WorkspaceNoteResponse>> cannot carry (fdw181-metadata-tenant, FDW-8978).
- Fdw.Services.Workspaces.Endpoints / **ListWorkspaceNotesEndpointBase** (member removed): was `Task<string?> ResolveSubjectLabel(string subjectKind, Guid subjectId, CancellationToken ct)` -> removed Changed in `1bc40a58c0` (FDW-8978; "FDW-8978: a workspace's notes are a discussion (kinds, replies, answered state, checked su"). Why it stays: ResolveSubjectLabel: the feature retires the two literals it chose a label by, a label is now stated by the package that owns the kind through IWorkspaceSubjectLabelSource; ToResponses: WorkspaceNoteProjector, shared by the create, list and answer routes, replaces it, and it can fail with a coded result, which Task<List<WorkspaceNoteResponse>> cannot carry (fdw181-metadata-tenant, FDW-8978).
- Fdw.Services.Workspaces.Endpoints / **WorkspaceNoteResponse** (member removed): was `Guid? PromotedToRequestId { get set }` -> removed Changed in `1bc40a58c0` (FDW-8978; "FDW-8978: a workspace's notes are a discussion (kinds, replies, answered state, checked su").
- Fdw.Sql.Workspace / **NullSqlWorkspace** (member removed): was `static readonly NullSqlWorkspace Instance` -> removed Changed in `7530d4d3ea` (FDW-9079; "FDW-9079: the null workspaces write their refusals to a log under their own code"). Why it stays: a shared static instance has no caller to give it a logger, and a refusal must write its one line to a logger the caller holds; construct one with the logger instead (fdw181-signin-lines, FDW-9079).
- Fdw.WebMcp.Hosting / **WebMcpHostSettingsReader** (member signature changed): was `WebMcpHostSettingsReader(IWebMcpConfigurationProvider configurations, ISecretManagerProvider secretManagers, IEffectiveSettingsProvider settingsProvider, ILogger<WebMcpHostSettingsReader>? logger = null)` -> now `WebMcpHostSettingsReader(IWebMcpConfigurationProvider configurations, ISecretManagerProvider secretManagers, IAuthenticationContextAccessor authenticationContext, IEffectiveSettingsProvider settingsProvider, ILogger<WebMcpHostSettingsReader>? logger = null)` Changed in `e177fbec98` (FDW-9246; "FDW-9246: a stored secret manager reference is looked up in the platform's scope").
- Fdw.Workspace.Roslyn / **NullRoslynWorkspace** (member removed): was `static NullRoslynWorkspace Instance { get }` -> removed Changed in `7530d4d3ea` (FDW-9079; "FDW-9079: the null workspaces write their refusals to a log under their own code"). Why it stays: a shared static instance has no caller to give it a logger, and a refusal must write its one line to a logger the caller holds; construct one with the logger instead (fdw181-signin-lines, FDW-9079).

# Kept: the 1.8.0 form stays and a new overload sits beside it (not breaks)

## Fdw.Commands.Data
- **BulkUpdateOptions** keeps `BulkUpdateOptions(IReadOnlyList<string> keyColumns, IReadOnlyList<string> writeColumns)`; added `BulkUpdateOptions(IReadOnlyList<string> keyColumns, UpdateFieldSelection selection)`

## Fdw.Commands.Data.Fluency
- **QueryCommandBuilder`1** keeps `QueryCommandBuilder<T> Join(string targetContainer, string leftColumn, string rightColumn, string joinType = "INNER")`; added `QueryCommandBuilder<T> Join(string targetContainer, IReadOnlyList<(string LeftColumn, string RightColumn)> conditions, string joinType, string? targetPath)`
- **QueryCommandBuilder`1** keeps `QueryCommandBuilder<T> Join(string targetContainer, string leftColumn, string rightColumn, string joinType = "INNER")`; added `QueryCommandBuilder<T> Join(string targetContainer, string leftColumn, string rightColumn, string joinType, string? targetPath)`
- **QueryCommandBuilder`1** keeps `QueryCommandBuilder<T> JoinFrom(string sourceContainer, string targetContainer, string leftColumn, string rightColumn)`; added `QueryCommandBuilder<T> JoinFrom(string sourceContainer, string targetContainer, string leftColumn, string rightColumn, string? targetPath)`

## Fdw.Data.Abstractions
- **ContainerSchema** keeps `IReadOnlyList<IField> GetReturnedFields(bool includeMetadata, bool includeDescriptions, bool includeKeys)`; added `IReadOnlyList<IField> GetReturnedFields(bool includeMetadata, bool includeDescriptions, bool includeKeys, bool includePrivileged)`

## Fdw.Data.Options.Abstractions
- **DataOptionOwnerKindBase** keeps `DataOptionOwnerKindBase(string name)`; added `DataOptionOwnerKindBase(string name, bool ownsRules, bool ownsDataSets)`

## Fdw.Documents.Records
- **ConnectionDocumentRecordStore** keeps `ConnectionDocumentRecordStore(IDocumentRecordConnection connection, Guid organizationId, Guid tenantId, ILogger<ConnectionDocumentRecordStore>? logger)`; added `ConnectionDocumentRecordStore(IDocumentRecordConnection connection, Guid organizationId, Guid tenantId, IReadOnlyList<ILinkTargetSource> sources, ILogger<ConnectionDocumentRecordStore>? logger)`

## Fdw.Services.Connections
- **DocumentRecordStores** keeps `DocumentRecordStores(IConnectionAssignmentConfigurationProvider assignments, IConnectionGrantConfigurationProvider grants, IDocumentRecordConnectionProvider connections, ILoggerFactory? loggerFactory, ILogger<DocumentRecordStores>? logger)`; added `DocumentRecordStores(IConnectionAssignmentConfigurationProvider assignments, IConnectionGrantConfigurationProvider grants, IDocumentRecordConnectionProvider connections, IEnumerable<ILinkTargetSource> linkTargetSources, ILoggerFactory? loggerFactory, ILogger<DocumentRecordStores>? logger)`

## Fdw.Services.Connections.Endpoints
- **ConnectionCreateDefaults** keeps `static IGenericResult<JsonElement> Fill(JsonElement body, IConnectionEndpointBehavior behavior, IServiceType connectionType, Lazy<IEffectiveSettingsProvider> settings, Guid? tenantId, string connectionName, ILogger logger)`; added `static Task<IGenericResult<JsonElement>> Fill(JsonElement body, IConnectionEndpointBehavior behavior, IServiceType connectionType, Lazy<IEffectiveSettingsProvider> settings, Guid? tenantId, string connectionName, ILogger logger, CancellationToken cancellationToken = default)`

## Fdw.Services.Data
- **CacheChangePollInterval** keeps `static IGenericResult<TimeSpan> Read(IEffectiveSettingsProvider? settings, TimeSpan declared, ILogger logger)`; added `static Task<IGenericResult<TimeSpan>> Read(IEffectiveSettingsProvider? settings, TimeSpan declared, ILogger logger, CancellationToken cancellationToken = default)`
- **DatabaseResetWatchInterval** keeps `static IGenericResult<TimeSpan> Read(IEffectiveSettingsProvider settings, ILogger logger)`; added `static Task<IGenericResult<TimeSpan>> Read(IEffectiveSettingsProvider settings, ILogger logger, CancellationToken cancellationToken = default)`

## Fdw.Services.Etl
- **PipelineRunClaimSettings** keeps `static IGenericResult<PipelineRunClaimSettings> Read(IEffectiveSettingsProvider settings, ILogger logger)`; added `static Task<IGenericResult<PipelineRunClaimSettings>> Read(IEffectiveSettingsProvider settings, ILogger logger, CancellationToken cancellationToken = default)`
- **PipelineExecutionQueue** keeps `PipelineExecutionQueue(int capacity, IPipelineRunRequestStore store, IPipelineRunStopCheck stops, ILogger<PipelineExecutionQueue>? logger = null)`; added `PipelineExecutionQueue(IPipelineRunRequestStore store, IPipelineRunStopCheck stops, ILogger<PipelineExecutionQueue>? logger = null)`
- **PipelineRunLimitCeilings** keeps `static IGenericResult<PipelineRunLimitCeilings> Read(IEffectiveSettingsProvider settings, Guid tenantId, ILogger logger)`; added `static Task<IGenericResult<PipelineRunLimitCeilings>> Read(IEffectiveSettingsProvider settings, Guid tenantId, ILogger logger, CancellationToken cancellationToken = default)`
- **PipelineRunLimits** keeps `static IGenericResult<PipelineRunLimitValues> Read(IEffectiveSettingsProvider settings, Guid? tenantId, ILogger logger)`; added `static Task<IGenericResult<PipelineRunLimitValues>> Read(IEffectiveSettingsProvider settings, Guid? tenantId, ILogger logger, CancellationToken cancellationToken = default)`
- **PipelineRunRestartLimit** keeps `static IGenericResult<int> Read(IEffectiveSettingsProvider settings, ILogger logger)`; added `static Task<IGenericResult<int>> Read(IEffectiveSettingsProvider settings, ILogger logger, CancellationToken cancellationToken = default)`
- **PipelineStopGrace** keeps `static IGenericResult<PipelineStopGrace> Read(IEffectiveSettingsProvider settings, ILogger logger)`; added `static Task<IGenericResult<PipelineStopGrace>> Read(IEffectiveSettingsProvider settings, ILogger logger, CancellationToken cancellationToken = default)`
- **PipelineTriggerQueueLimit** keeps `static IGenericResult<int> Read(IEffectiveSettingsProvider settings, ILogger logger)`; added `static Task<IGenericResult<int>> Read(IEffectiveSettingsProvider settings, ILogger logger, CancellationToken cancellationToken = default)`
- **CalculationLimitSettings** keeps `static IGenericResult<CalculationLimits> Read(IEffectiveSettingsProvider settings, ILogger logger)`; added `static Task<IGenericResult<CalculationLimits>> Read(IEffectiveSettingsProvider settings, ILogger logger, CancellationToken cancellationToken = default)`
- **CalculationLimitSettings** keeps `static IGenericResult<SetLimits> ReadSet(IEffectiveSettingsProvider settings, ILogger logger)`; added `static Task<IGenericResult<SetLimits>> ReadSet(IEffectiveSettingsProvider settings, ILogger logger, CancellationToken cancellationToken = default)`

## Fdw.Services.Notifications
- **NotificationSettings** keeps `static IGenericResult ApplyNew(INotificationType type, INotificationImplementationConfiguration configuration, IReadOnlyDictionary<string, JsonElement>? values, Lazy<IEffectiveSettingsProvider>? settings, Guid? tenantId, string name, ILogger logger)`; added `static Task<IGenericResult> ApplyNew(INotificationType type, INotificationImplementationConfiguration configuration, IReadOnlyDictionary<string, JsonElement>? values, Lazy<IEffectiveSettingsProvider>? settings, Guid? tenantId, string name, ILogger logger, CancellationToken cancellationToken = default)`

## Fdw.Services.Pipelines
- **PipelineEventRelaySwitch** keeps `IGenericResult<bool> IsOn()`; added `Task<IGenericResult<bool>> IsOn(CancellationToken cancellationToken = default)`

## Fdw.Services.Pipelines.Endpoints
- **GraphContainerDepthJudgment** keeps `static IGenericResult Judge(GraphPipelineConfiguration graph, IEffectiveSettingsProvider settings, Guid? tenantId, ILogger logger)`; added `static Task<IGenericResult> Judge(GraphPipelineConfiguration graph, IEffectiveSettingsProvider settings, Guid? tenantId, ILogger logger, CancellationToken cancellationToken = default)`
- **GraphRunLimitJudgment** keeps `static IGenericResult Judge(GraphPipelineConfiguration graph, IEffectiveSettingsProvider settings, Guid? tenantId, ILogger logger)`; added `static Task<IGenericResult> Judge(GraphPipelineConfiguration graph, IEffectiveSettingsProvider settings, Guid? tenantId, ILogger logger, CancellationToken cancellationToken = default)`
- **ListPipelineTemplatesEndpointBase** keeps `ListPipelineTemplatesEndpointBase(ILogger<ListPipelineTemplatesEndpointBase> logger, PipelineServiceConfigurationProvider provider)`; added `ListPipelineTemplatesEndpointBase(ILogger<ListPipelineTemplatesEndpointBase> logger, PipelineServiceConfigurationProvider provider, ITagService? tags)`

## Fdw.Services.RateLimiting
- **RateLimitAllowances** keeps `static IGenericResult<RateLimitAllowance> Read(IEffectiveSettingsProvider settings, IRateLimitPolicy policy, Guid? tenantId, ILogger logger)`; added `static Task<IGenericResult<RateLimitAllowance>> Read(IEffectiveSettingsProvider settings, IRateLimitPolicy policy, Guid? tenantId, ILogger logger, CancellationToken cancellationToken = default)`

## Fdw.Services.SecretManagers.Endpoints
- **SecretManagerSettings** keeps `static IGenericResult<ISecretManagerImplementationConfiguration> ReadNew(string typeName, JsonElement? sent, string name, Lazy<IEffectiveSettingsProvider> settings, Guid? tenantId, ILogger logger)`; added `static Task<IGenericResult<ISecretManagerImplementationConfiguration>> ReadNew(string typeName, JsonElement? sent, string name, Lazy<IEffectiveSettingsProvider> settings, Guid? tenantId, ILogger logger, CancellationToken cancellationToken = default)`

## Fdw.Services.Settings
- **ConfigurationCreateDefaults** keeps `static IGenericResult<JsonObject> Fill(JsonObject body, Type configurationType, IServiceType? option, Func<string, bool> isStated, Lazy<IEffectiveSettingsProvider> settings, Guid? tenantId, string ownerKind, string ownerName, ILogger logger)`; added `static Task<IGenericResult<JsonObject>> Fill(JsonObject body, Type configurationType, IServiceType? option, Func<string, bool> isStated, Lazy<IEffectiveSettingsProvider> settings, Guid? tenantId, string ownerKind, string ownerName, ILogger logger, CancellationToken cancellationToken = default)`
- **DefaultEffectiveSettingsProvider** keeps `IGenericResult<StatedSetting<T>> Read<T>(string settingName, Guid? tenantId = null, string? roleName = null)`; added `Task<IGenericResult<StatedSetting<T>>> Read<T>(string settingName, Guid? tenantId, string? roleName, CancellationToken cancellationToken = default)`
- **IEffectiveSettingsProvider** keeps `IGenericResult<StatedSetting<T>> Read<T>(string settingName, Guid? tenantId = null, string? roleName = null)`; added `Task<IGenericResult<StatedSetting<T>>> Read<T>(string settingName, Guid? tenantId, string? roleName, CancellationToken cancellationToken = default)`
- **InstanceDefault** keeps `static IGenericResult<T> Resolve<T>(T? stated, Lazy<IEffectiveSettingsProvider>? settings, string setting, Guid? tenantId, string ownerKind, string ownerName, string field, ILogger logger) where T: struct`; added `static Task<IGenericResult<T>> Resolve<T>(T? stated, Lazy<IEffectiveSettingsProvider>? settings, string setting, Guid? tenantId, string ownerKind, string ownerName, string field, ILogger logger, CancellationToken cancellationToken = default) where T: struct`
- **InstanceDefault** keeps `static IGenericResult<T> ResolveForType<T>(T? stated, Lazy<IEffectiveSettingsProvider>? settings, string setting, string? typeName, Guid? tenantId, string ownerKind, string ownerName, string field, ILogger logger) where T: struct`; added `static Task<IGenericResult<T>> ResolveForType<T>(T? stated, Lazy<IEffectiveSettingsProvider>? settings, string setting, string? typeName, Guid? tenantId, string ownerKind, string ownerName, string field, ILogger logger, CancellationToken cancellationToken = default) where T: struct`
- **InstanceDefault** keeps `static IGenericResult<string> ResolveText(string? stated, Lazy<IEffectiveSettingsProvider>? settings, string setting, Guid? tenantId, string ownerKind, string ownerName, string field, ILogger logger)`; added `static Task<IGenericResult<string>> ResolveText(string? stated, Lazy<IEffectiveSettingsProvider>? settings, string setting, Guid? tenantId, string ownerKind, string ownerName, string field, ILogger logger, CancellationToken cancellationToken = default)`
- **InstanceDefault** keeps `static IGenericResult<string> ResolveTextForType(string? stated, Lazy<IEffectiveSettingsProvider>? settings, string setting, string? typeName, Guid? tenantId, string ownerKind, string ownerName, string field, ILogger logger)`; added `static Task<IGenericResult<string>> ResolveTextForType(string? stated, Lazy<IEffectiveSettingsProvider>? settings, string setting, string? typeName, Guid? tenantId, string ownerKind, string ownerName, string field, ILogger logger, CancellationToken cancellationToken = default)`

## Fdw.Services.Workspaces.Abstractions
- **WorkspaceResourceKindBase** keeps `WorkspaceResourceKindBase(string name, bool canBeOwned, bool releasedOnArchive, bool releaseIsDecided)`; added `WorkspaceResourceKindBase(string name, bool canBeOwned, bool releasedOnArchive, bool releaseIsDecided, bool canBePromoted)`
- **WorkspaceResourceKindBase** keeps `WorkspaceResourceKindBase(string name, bool canBeOwned, bool releasedOnArchive, bool releaseIsDecided)`; added `WorkspaceResourceKindBase(string name, bool canBeOwned, bool releasedOnArchive, bool releaseIsDecided, bool canBePromoted, WorkspaceLinkHolder? heldBy)`

## Fdw.Services.Workspaces.Endpoints
- **CreateWorkspaceNoteEndpointBase** keeps `CreateWorkspaceNoteEndpointBase(ILogger<CreateWorkspaceNoteEndpointBase> logger, IWorkspaceConfigurationProvider workspaces, INoteConfigurationProvider notes, IUserConfigurationProvider users, IAuthenticationContextAccessor authContext, IDataSetConfigurationProvider dataSets, IWorkspaceAccessPolicy access)`; added `CreateWorkspaceNoteEndpointBase(ILogger<CreateWorkspaceNoteEndpointBase> logger, IWorkspaceConfigurationProvider workspaces, INoteConfigurationProvider notes, IUserConfigurationProvider users, IAuthenticationContextAccessor authContext, IWorkspaceSubjectLabels labels, IWorkspaceAccessPolicy access)`
- **ListWorkspaceNotesEndpointBase** keeps `ListWorkspaceNotesEndpointBase(ILogger<ListWorkspaceNotesEndpointBase> logger, IWorkspaceConfigurationProvider workspaces, INoteConfigurationProvider notes, IUserConfigurationProvider users, IDataSetConfigurationProvider dataSets, IWorkspaceAccessPolicy access)`; added `ListWorkspaceNotesEndpointBase(ILogger<ListWorkspaceNotesEndpointBase> logger, IWorkspaceConfigurationProvider workspaces, INoteConfigurationProvider notes, IUserConfigurationProvider users, IWorkspaceSubjectLabels labels, IWorkspaceAccessPolicy access)`

## Fdw.Web.RestEndpoints
- **PaginationQuery** keeps `static IGenericResult<PaginatedListRequest> Parse(HttpContext context, ILogger logger)`; added `static Task<IGenericResult<PaginatedListRequest>> Parse(HttpContext context, ILogger logger, CancellationToken cancellationToken = default)`
- **PaginationQuery** keeps `static IGenericResult<PaginatedListRequest> Resolve(HttpContext context, ILogger logger, int skip, int? requestedTake)`; added `static Task<IGenericResult<PaginatedListRequest>> Resolve(HttpContext context, ILogger logger, int skip, int? requestedTake, CancellationToken cancellationToken = default)`
- **PaginationQuery** keeps `static IGenericResult<PaginatedListRequest> ResolvePage(HttpContext context, ILogger logger, int page, int? requestedPageSize)`; added `static Task<IGenericResult<PaginatedListRequest>> ResolvePage(HttpContext context, ILogger logger, int page, int? requestedPageSize, CancellationToken cancellationToken = default)`
- **PaginationQuery** keeps `static IGenericResult<int> ResolveBatchSize(HttpContext context, ILogger logger)`; added `static Task<IGenericResult<int>> ResolveBatchSize(HttpContext context, ILogger logger, CancellationToken cancellationToken = default)`
- **PaginationQuery** keeps `static IGenericResult<int> ResolveCalculatedRowCap(HttpContext context, ILogger logger)`; added `static Task<IGenericResult<int>> ResolveCalculatedRowCap(HttpContext context, ILogger logger, CancellationToken cancellationToken = default)`

# New abstract, required or interface members implementers must add (new in 1.8.1; not 1.8.0 breaks for callers)

## Fdw.Commands.Data.Abstractions
- **IQueryCommand**: `bool IncludePrivileged { get }`
- **IStatedFieldsCommand**: `UpdateFieldSelection? Selection { get }`

## Fdw.Data.Abstractions
- **IDataType**: `bool Reads(object? value)`
- **IDataType**: `bool Reads(object? value, out object? read)`
- **IJoinExpression**: `string? TargetPathName { get }`
- **IUnionBranch**: `string? PathName { get }`

## Fdw.Data.DataSets.Abstractions
- **IDataSetExecutionContext**: `ILogger Logger { get }`

## Fdw.Data.Options.Abstractions
- **IDataOptionOwnerKind**: `bool OwnsDataSets { get }`
- **IDataOptionOwnerKind**: `bool OwnsRules { get }`

## Fdw.Documents.Records.Abstractions
- **IAttributeDefinition**: `IReadOnlyList<IAttributeChoice> Choices { get }`
- **IAttributeDefinition**: `string? ChoicesFrom { get }`
- **IAttributeDefinition**: `bool Required { get }`
- **IAttributeDefinition**: `bool Searchable { get }`
- **IDocumentDefinitions`1**: `Task<IGenericResult> Remove(Guid tenantId, Guid? organizationId, Guid definitionId, CancellationToken cancellationToken = default)`
- **IDocumentDefinitions`1**: `Task<IGenericResult> Save(T definition, CancellationToken cancellationToken = default)`
- **IDocumentRecordStore**: `Guid OrganizationId { get }`
- **IDocumentRecordStore**: `IDocumentDefinitions<IReminderRuleDefinition> ReminderRules { get }`
- **IDocumentRecordStore**: `IRequirementHistory RequirementHistory { get }`
- **IDocumentRecordStore**: `IDocumentDefinitions<IRequirementOutcomeDefinition> RequirementOutcomes { get }`
- **IDocumentRecordStore**: `IDocumentDefinitions<IRequirementStatusDefinition> RequirementStatuses { get }`
- **IDocumentRecordStore**: `Guid TenantId { get }`
- **IDocumentRecordStore**: `IDocumentDefinitions<IWorkflowDefinition> Workflows { get }`
- **IDocumentTypeDefinition**: `IReadOnlyList<IDocumentTypeAttribute> Attributes { get }`
- **IDocumentTypeDefinition**: `string? Classification { get }`
- **IDocumentTypeDefinition**: `IReadOnlyList<IDocumentTypeCopyRule> CopyRules { get }`
- **IDocumentTypeDefinition**: `IDefinitionPrincipal? Custodian { get }`
- **IDocumentTypeDefinition**: `string? Description { get }`
- **IDocumentTypeDefinition**: `int? HideAfterRecordedDays { get }`
- **IDocumentTypeDefinition**: `int? PurgeAfterHiddenDays { get }`
- **IDocumentTypeDefinition**: `string? SettingsJson { get }`
- **IDocumentTypeDefinition**: `string? Workflow { get }`
- **IRecordRequirement**: `DateTimeOffset? DueDate { get }`
- **IRecordRequirement**: `Guid? RuleId { get }`
- **IRecordRequirement**: `string Status { get }`
- **IRecordRequirements**: `Task<IGenericResult<IReadOnlyList<IRecordRequirement>>> InStatuses(Guid organizationId, IReadOnlyList<string> statuses, DateOnly? dueOnOrBefore, int skip, int take, CancellationToken cancellationToken = default)`
- **IRecordRequirements**: `Task<IGenericResult<IReadOnlyList<IRecordRequirement>>> ListByStatus(Guid organizationId, string? status, CancellationToken cancellationToken = default)`
- **IRecordRequirements**: `Task<IGenericResult<long>> Move(Guid organizationId, IRecordRequirement requirement, IRequirementEvent step, long expectedRevision, CancellationToken cancellationToken = default)`
- **IReminderEntry**: `string Channel { get }`
- **IReminderEntry**: `bool Delivered { get }`
- **IReminderEntry**: `Guid? DocumentId { get }`
- **IReminderEntry**: `string Level { get }`
- **IReminderEntry**: `string? Note { get }`
- **IReminderEntry**: `IReadOnlyList<string> Recipients { get }`
- **IReminderEntry**: `Guid? RuleId { get }`
- **IReminderEntry**: `string RuleName { get }`
- **IReminderLog**: `Task<IGenericResult<IReadOnlyList<IReminderEntry>>> ListForDocument(Guid organizationId, Guid documentId, CancellationToken cancellationToken = default)`
- **IReminderLog**: `Task<IGenericResult<IReadOnlyList<IReminderEntry>>> ListLatest(Guid organizationId, int skip, int take, CancellationToken cancellationToken = default)`
- **IReminderLog**: `Task<IGenericResult<IReadOnlyList<IReminderEntry>>> ListLatest(Guid organizationId, int take, CancellationToken cancellationToken = default)`
- **IRequirementRuleDefinition**: `IDefinitionPrincipal? Assignee { get }`
- **IRequirementRuleDefinition**: `int? DueDays { get }`
- **IRequirementRuleDefinition**: `string Name { get }`
- **IRequirementRuleDefinition**: `string? OpensAfter { get }`
- **IWorkflowStageDefinition**: `IDefinitionPrincipal? ApprovedBy { get }`
- **IWorkflowStageDefinition**: `int? DaysAllowed { get }`
- **IWorkflowStageDefinition**: `string? Marks { get }`
- **IWorkflowStageDefinition**: `string? Workflow { get }`

## Fdw.Operations.Abstractions
- **IEscalationRecipientType**: `Task<IGenericResult> Admit(string recipient, IOutboundAddressPolicy addresses, IRecipientDomainPolicy domains, ILogger logger, CancellationToken cancellationToken = default)` (FDW-9245)

## Fdw.Services
- **IConfigurationPlacement**: `Task<IGenericResult> PlaceIn(PlacementRequest request, Guid workspaceId, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)` (FDW-9475; a create that states its owning workspace places the item there)
- **IConfigurationPlacement**: `Task<IGenericResult> Reown(PlacementRequest request, Guid workspaceId, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)`
- **IConfigurationPlacement**: `Task<IGenericResult<Guid>> ResolvePlace(PlacementRequest request, string place, CancellationToken cancellationToken = default)` (FDW-9475; the stated workspace is resolved to its id before the member is made)

## Fdw.Services.Abstractions
- **ICitedConfigurations**: `Task<IGenericResult<Guid>> TenantOf(Citation citation, Guid id, CancellationToken cancellationToken = default)`
- **IDomainConfigurationProvider**: `Task<IGenericResult<Guid>> TenantOf(Guid id, CancellationToken cancellationToken = default)`

## Fdw.Services.Calculations.Abstractions
- **ICalculationScope**: `ILogger Logger { get }`

## Fdw.Services.Connections
- **ConnectionTypeBase**: `protected abstract IGenericResult<IReadOnlyList<Uri>> DecideAddressesCalled(TConfiguration configuration, ILogger logger)` (FDW-9221)

## Fdw.Services.Connections.Abstractions
- **IConnectionImplementationConfiguration**: `Guid? SecretReferenceStatedBy { get set }` (FDW-9302; the platform administrator who stated the connection's external credential reference, kept on the connection domain row; a connection configuration type declares it)
- **IConnectionType**: `IGenericResult<IReadOnlyList<Uri>> AddressesCalled(IConnectionImplementationConfiguration configuration, ILogger logger)` (FDW-9221)
- **ISqlDialect**: `string BooleanLiteral(bool value)` (FDW-9273; a boolean filter value is written as the dialect's literal)

## Fdw.Services.Connections.MsSql
- **IAzureAdMode**: `IGenericResult Apply(SqlConnectionStringBuilder builder, IReadOnlyDictionary<string, string?> values, string? resolvedPassword)` (FDW-9207)
- **MsSqlAuthenticationConfiguration**: `abstract IGenericResult ApplyAuthentication(SqlConnectionStringBuilder builder, IReadOnlyDictionary<string, string?> values, string? resolvedPassword, ILogger logger)` (FDW-9207)

## Fdw.Services.Connections.PostgreSql
- **PostgreSqlAuthenticationConfiguration**: `abstract IGenericResult ApplyAuthentication(NpgsqlConnectionStringBuilder builder, IReadOnlyDictionary<string, string?> values, string? resolvedPassword, ILogger logger)` (FDW-9207)

## Fdw.Services.Data
- **IDataStoreItemOwnership**: `Task<IGenericResult> RecordLend(Guid storeId, DataStoreItemAddress item, DataPathConfiguration path, DataContainerConfiguration? container, IWorkspaceImplementationConfiguration workspace, DataStoreWritePermit permit, CancellationToken cancellationToken = default)`

## Fdw.Services.DataVault.Abstractions
- **IDataVaultImplementationConfiguration**: `Guid? SecretReferenceStatedBy { get set }` (FDW-9354; the platform administrator who stated the pepper reference)

## Fdw.Services.Identity.Abstractions
- **IIdentityService**: `Guid IdentityId { get }` (FDW-9304; the identity row's own id, which keys the token cache)

## Fdw.Services.Notifications
- **NotificationTypeBase**: `protected abstract IGenericResult<IReadOnlyList<Uri>> DecideAddressesCalled(TConfiguration configuration, ILogger logger)` (FDW-9245)

## Fdw.Services.Notifications.Abstractions
- **INotificationImplementationConfiguration**: `Guid? SecretReferenceStatedBy { get set }` (FDW-9223; the interface now extends `ISecretReference`, which also declares `SecretManagerName` and `SecretKeyName`)
- **INotificationType**: `IGenericResult<IReadOnlyList<Uri>> AddressesCalled(INotificationImplementationConfiguration configuration, ILogger logger)` (FDW-9245)

## Fdw.Services.Workspaces
- **INoteImplementationConfiguration**: `DateTimeOffset? AnsweredAt { get set }`
- **INoteImplementationConfiguration**: `Guid? AnsweredByUserId { get set }`
- **INoteImplementationConfiguration**: `bool IsAnswered { get set }`
- **INoteImplementationConfiguration**: `string NoteKind { get set }`
- **INoteImplementationConfiguration**: `Guid? ParentNoteId { get set }`
- **IWorkspaceImplementationConfiguration**: `IList<WorkspacePromotionConfiguration> Promotions { get set }`

## Fdw.Services.Workspaces.Abstractions
- **IWorkspaceResourceKind**: `bool CanBePromoted { get }`
- **IWorkspaceResourceKind**: `WorkspaceLinkHolder? HeldBy { get }`
