# Message codes renumbered in 2.0 (FDW-10126)

A code's number, divided by 10000, is its category. The category chooses the HTTP status a caller is answered, whether the failure
is retried, and whether it counts toward failure thresholds. The codes below were numbered in a category that does not match what they
mean. Each now has a number in the right one. The text of every message is unchanged.

If your code, an alert or a saved log query matches on an old code, change it to the new one. If a client acts on an HTTP status,
read the first table.

Every message 2.0 renumbers, with the ones that are only written to the log, is in `RESULTCODE-RENUMBERING.tsv` at the root of the
repository.

## The caller is answered another status (57)

| Old code | New code | Status before | Status after | Message or code | Reason |
|---|---|---|---|---|---|
| ABSTRACTIONS3-41001 | ABSTRACTIONS3-90004 | 409 Conflict | 500 Internal | `HealthMonitorLog.CommandsNotSupported` | 'does not accept commands': NotSupported 90004, not a Conflict |
| ABSTRACTIONS6-21002 | ABSTRACTIONS6-131000 | 400 Validation | 413 PayloadTooLarge | `ConnectionLimitLog.MaxResultSizeExceeded` | the result is larger than the connection's cap: PayloadTooLarge |
| ABSTRACTIONS6-81001 | ABSTRACTIONS6-111000 | 503 Transient | 504 GatewayTimeout | `ConnectionLimitLog.QueryTimeoutExceeded` | the configured query timeout was exceeded: GatewayTimeout |
| ABSTRACTIONS6-81003 | ABSTRACTIONS6-151005 | 503 Transient | 429 TooManyRequests | `ConnectionLimitLog.ConcurrencyBlocked` | the concurrency cap on the connection was reached: TooManyRequests |
| AUTHENTICATION-91194 | AUTHENTICATION-31264 | 500 Internal | 404 Missing | `BindingLog.TenantUnknown` | the user has no tenant: absent |
| AUTHENTICATION-91241 | AUTHENTICATION-51273 | 500 Internal | 401 Auth | `PasswordCredentialLog.Refused` | the credential presented was not accepted: Auth |
| AUTHENTICATION-91242 | AUTHENTICATION-21309 | 500 Internal | 400 Validation | `PasswordCredentialLog.NothingPresented` | no username and password to prove a caller by: a missing input, Validation, as AUTHENTICATION-20002 (CredentialRefusals.NotPresented) already answers 400 |
| DATA-20007 | DATA-103212 | 400 Validation | 403 Forbidden | `HostDeclaredStoreRefusedCode` | a request refused because the caller may not use a host-declared store: a permission refusal, Forbidden |
| DATA-21101 | DATA-131000 | 400 Validation | 413 PayloadTooLarge | `DataSetRowReaderLog.OverRowCap` | the data set holds more rows than the cap allows reading: too large |
| DATA-40001 | DATA-31577 | 409 Conflict | 404 Missing | `DataSetResolverLog.ParentMissing` | the view a variation narrows is not there: absent, not a Conflict |
| DATA-40002 | DATA-21806 | 409 Conflict | 400 Validation | `DataSetResolverLog.ChainTooDeep` | a variation chain longer than the stated limit is refused: input over a limit, Validation. 40002 is canonical VersionConflict in the catalog and this is not a version conflict, so it must leave 40002 |
| DATA-41009 | DATA-31574 | 409 Conflict | 404 Missing | `DataStoreLoaderLog.LeafFieldHasNoChild` | a leaf field has no child of that name: absent, not a conflict |
| DATA-61017 | DATA-41763 | 500 Configuration | 409 Conflict | `ConfigurationGatewayAlreadyRegisteredCode` | a second registration of an existing gateway: Conflict |
| DATA-61020 | DATA-21803 | 500 Configuration | 400 Validation | `ConfigurationGatewayProviderLog.ConnectionNameMissing` | a required input (the connection name) was not supplied: Validation |
| DATA-61021 | DATA-21804 | 500 Configuration | 400 Validation | `ConfigurationGatewayProviderLog.GatewayNull` | a required input (the gateway to register) was null: Validation |
| DATA-61023 | DATA-21805 | 500 Configuration | 400 Validation | `ConfigurationGatewayProviderLog.GatewayNamesNoConnection` | a required input (the gateway's connection name) is not stated: Validation |
| DATA-61024 | DATA-31576 | 500 Configuration | 404 Missing | `ConfigurationGatewayLog.ResolveContainerNotFoundInAnyPath` | the container is in no path of the store: absent |
| DATA-61025 | DATA-21802 | 500 Configuration | 400 Validation | `ConfigurationGatewayLog.ResolveContainerEmpty` | a required input (the container) is empty: Validation |
| DATA-71003 | DATA-91571 | 502 Dependency | 500 Internal | `ConfigurationGatewayLog.ExecuteException` | an exception thrown by Execute: unexpected |
| DATASETS-41000 | DATASETS-61006 | 409 Conflict | 500 Configuration | `DataSetSourceMapperLog.TransformTypeNotFieldTransformer` | a mapping names an operation that is not a field transformer: the mapping's configuration is wrong, not a Conflict |
| DATASETS-91000 | DATASETS-21101 | 500 Internal | 400 Validation | `DataSetSourceMapperLog.PayloadParseFailed` | the payload could not be parsed: bad input |
| DATASETS-91001 | DATASETS-21102 | 500 Internal | 400 Validation | `DataSetSourceMapperLog.RecordSelectorFailed` | the record selector failed on the payload: bad input |
| DATASETS-91002 | DATASETS-21103 | 500 Internal | 400 Validation | `DataSetSourceMapperLog.FieldExtractionFailed` | the field XPath failed on the payload: bad input |
| DATASETS-91005 | DATASETS-21104 | 500 Internal | 400 Validation | `FieldTransformerLog.InputNotConvertibleToLong` | the input value cannot be converted: bad input |
| DATASETS-91007 | DATASETS-21105 | 500 Internal | 400 Validation | `FieldTransformerLog.DivisionByZero` | the divisor of the data is zero: bad input |
| DATAVAULT-41001 | DATAVAULT-90004 | 409 Conflict | 500 Internal | `DataVaultLog.GenericCommandRejected` | 'vaults expose no generic commands': NotSupported 90004, not a Conflict |
| DDL-70001 | DDL-91013 | 502 Dependency | 500 Internal | `CommandGenerationFailedCode` | any exception inside in-memory text generation: unexpected, not a Dependency (no I/O) |
| DDL-90001 | DDL-21037 | 500 Internal | 400 Validation | `PrimaryKeyNameMissingCode` | a command that lacks a name: bad input |
| ETL-41000 | ETL-90004 | 409 Conflict | 500 Internal | `EtlLog.CommandExecutionNotSupported` | 'does not support generic command execution': NotSupported 90004, not a Conflict |
| HOSTING-40000 | HOSTING-61018 | 409 Conflict | 500 Configuration | `WebMcpLog.NoRouteTable` | same as the MCP bridge: no route table on this host |
| HTTP-80000 | HTTP-111000 | 503 Transient | 504 GatewayTimeout | `RequestTimeoutCode` | an HTTP request to the remote timed out: GatewayTimeout, not Transient |
| MCPBRIDGE-40000 | MCPBRIDGE-61006 | 409 Conflict | 500 Configuration | `McpBridgeLog.NoRouteTable` | this host has no route table to map onto: a host set-up fault, not a Conflict |
| MSSQL-51000 | MSSQL-21037 | 401 Auth | 400 Validation | `AuthenticationValidationFailedCode` | an authentication setting is missing or wrong in the connection's configuration: Validation, not Auth (a configuration of the connection, not a credential refusal) |
| PGSQL-50000 | PGSQL-21037 | 401 Auth | 400 Validation | `AuthenticationValidationFailedCode` | a missing or wrong authentication setting, Validation |
| PGSQL-71005 | PGSQL-90002 | 502 Dependency | 500 Internal | `PostgreSqlConnectionLog.MappingFailed` | mapping a type failed: the catalog's canonical ConversionFailed 90002, which MsSqlConnectionLogger.MappingFailed already carries |
| SCHEDULING-41000 | SCHEDULING-91013 | 409 Conflict | 500 Internal | `SchedulingLogger.ManualTriggerCannotComputeNextRunTime` | as the event trigger: NotSupported 90004 |
| SCHEDULING-41001 | SCHEDULING-91014 | 409 Conflict | 500 Internal | `SchedulingLogger.EventTriggerCannotComputeNextRunTime` | 'event triggers have no automatic next run time': an operation this trigger type does not do, the catalog's NotSupported 90004 |
| SERVICES-21068 | SERVICES-61093 | 400 Validation | 500 Configuration | `DefaultConfigurationProviderLog.ChildCascadeModeUnknown` | a configuration type declares a cascade mode nothing implements: a declaration fault |
| SERVICES-21069 | SERVICES-61094 | 400 Validation | 500 Configuration | `DefaultConfigurationProviderLog.ChildLogicalKeyNotDeclared` | a container hangs from its owner's Id and declares no logical key: a declaration fault |
| SERVICES-21080 | SERVICES-91718 | 400 Validation | 500 Internal | `DefaultConfigurationProviderLog.TreeAsOfNotSupported` | a tree cannot be read as of a past instant: the catalog's canonical NotSupported, 90004 (the catalog places NotSupported in category 9) |
| SERVICES-21711 | SERVICES-61095 | 400 Validation | 500 Configuration | `DefaultConfigurationProviderLog.PlacementUnavailable` | 'this host registers no placement': the host is not set up for it |
| SERVICES-31000 | SERVICES-61096 | 404 Missing | 500 Configuration | `DefaultConfigurationProviderLog.ContainerNotFoundInStore` | a container the configuration names is not in its store: a configuration fault |
| SERVICES-31001 | SERVICES-61097 | 404 Missing | 500 Configuration | `DefaultConfigurationProviderLog.NoSuitableKeyForContainer` | no key the container declares can be used: a configuration fault |
| SERVICES-31004 | SERVICES-61098 | 404 Missing | 500 Configuration | `DefaultConfigurationProviderLog.OwnerLogicalKeyMissing` | an owner type's container declares no logical key: a configuration fault |
| SERVICES-31005 | SERVICES-21791 | 404 Missing | 400 Validation | `DefaultConfigurationProviderLog.OwnerLogicalKeyEmpty` | an owner passed with an empty logical key: a bad argument |
| SERVICES-31006 | SERVICES-61099 | 404 Missing | 500 Configuration | `DefaultConfigurationProviderLog.DataStoreNotFound` | the data store the configuration names is not on the gateway: a configuration fault |
| SERVICES-31007 | SERVICES-61100 | 404 Missing | 500 Configuration | `DefaultConfigurationProviderLog.PathNotFound` | the path the configuration names is not in the store: a configuration fault |
| SERVICES-31008 | SERVICES-61101 | 404 Missing | 500 Configuration | `DefaultConfigurationProviderLog.ContainerKeyNotDeclared` | a container declares no key of the type asked for: a configuration fault |
| SERVICES-91003 | SERVICES-21714 | 500 Internal | 400 Validation | `DefaultConfigurationProviderLog.UntypedSaveTypeMismatch` | the caller saved a value of a type the provider does not handle: the caller's mistake |
| SIGNIN-91520 | SIGNIN-71007 | 500 Internal | 502 Dependency | `SignInRecordLog.Failed` | the sign-in record could not be written to the store: a dependency, which loses the gateway's retryable band as Internal |
| SIGNIN-91521 | SIGNIN-71008 | 500 Internal | 502 Dependency | `SignInRecordLog.ReadFailed` | the last sign-ins could not be read from the store: a dependency |
| SIGNIN-91522 | SIGNIN-71009 | 500 Internal | 502 Dependency | `SignInRecordLog.ListFailed` | the sign-ins could not be read from the store: a dependency |
| SQLITE-50000 | SQLITE-21041 | 401 Auth | 400 Validation | `AuthenticationValidationFailedCode` | a missing or wrong authentication setting, Validation |
| TOKENMANAGER-91196 | TOKENMANAGER-71007 | 500 Internal | 502 Dependency | `RevocationLog.RevokeFailed` | the revocation store failed: a dependency |
| TOKENMANAGER-91198 | TOKENMANAGER-71008 | 500 Internal | 502 Dependency | `RevocationLog.CheckFailed` | the revocation store failed: a dependency |
| TOKENMANAGER-91207 | TOKENMANAGER-71009 | 500 Internal | 502 Dependency | `RevocationLog.UserRevokeFailed` | the revocation store failed ending a user's sessions: a dependency |
| USERS-51100 | USERS-32737 | 401 Auth | 404 Missing | `UserNamesLog.AccountNotFound` | the signed-in person has no user account: absent |

## The status stays the same (15)

| Old code | New code | Message or code | Reason |
|---|---|---|---|
| ABSTRACTIONS2-91003 | ABSTRACTIONS2-61006 | `RowSourceLog.FormatChoiceNotStated` | a stored container states no choice its row format needs: configuration |
| ABSTRACTIONS2-91004 | ABSTRACTIONS2-61007 | `RowSourceLog.FormatChoiceNotUsable` | a stored format choice cannot be used as written: configuration |
| DATA-91016 | DATA-61571 | `DataStoreLoaderLog.BuilderConfigureWrongType` | a builder was handed a configuration of the wrong type; the same condition in the services domain is InvalidConfigurationType 60003 (Configuration) |
| DATASETS-90003 | DATASETS-61009 | `DataSetStatusWindowNotStatedCode` | a setting that is not stated: configuration |
| DATASETS-91010 | DATASETS-61007 | `FieldTransformerLog.ParameterNameMissing` | the transform's 'name' parameter is not configured: configuration |
| DATASETS-91011 | DATASETS-61008 | `FieldTransformerLog.ParameterNameUnknown` | the transform's configured name is not a run parameter: configuration |
| MSSQL-40002 | MSSQL-41009 | `MsSqlConnectionLogger.SqlStageRowCountMismatch` | the absent-key sweep was refused because the staged row count did not match: stays a Conflict (4) but is not a version conflict, so it moves off the canonical 40002 to its package's own number |
| SERVICES-61018 | SERVICES-91107 | `DefaultConfigurationProviderLog.WriteReturnedNoRow` | the write answered success with no key values for the row |
| SERVICES-61027 | SERVICES-91106 | `DefaultConfigurationProviderLog.ChildQueryReturnedNoResult` | success with no result for the child query |
| SERVICES-61030 | SERVICES-91108 | `DefaultConfigurationProviderLog.DomainPageReturnedNoResult` | success with no page |
| SERVICES-61060 | SERVICES-91103 | `ConfigurationRowReaderLog.CountReturnedNoResult` | same as 61062: success with no number |
| SERVICES-61061 | SERVICES-91104 | `ConfigurationRowReaderLog.PageReturnedNoResult` | same as 61062: success with no page |
| SERVICES-61062 | SERVICES-91717 | `ConfigurationRowReaderLog.AllReturnedNoResult` | the gateway answered success with no value, which its contract does not allow: unexpected state in a callee |
| SERVICES-61084 | SERVICES-91105 | `DefaultConfigurationProviderLog.DomainListReturnedNoResult` | success with no list |
| SERVICES-91005 | SERVICES-61092 | `DefaultConfigurationProviderLog.ProviderCannotJoinWrite` | a registered implementation provider cannot join a unit of work: a registration fault |

## Only written to the log, never returned (17)

| Old code | New code | Message or code | Reason |
|---|---|---|---|
| ABSTRACTIONS9-71004 | ABSTRACTIONS9-11006 | `ClientLog.UpstreamBodyNotJson` | only logged; failure band with level Information: a log line, which the catalog places in band 1's open range (section 2) |
| AGGREGATIONS-31000 | AGGREGATIONS-11006 | `AggregationCalculationLogger.NoRecordsFound` | no production call site in this tree; failure band with level Debug: a log line, which the catalog places in band 1's open range (section 2) |
| AUTHVALIDATION-31100 | AUTHVALIDATION-11501 | `AuthenticationValidationLog.SchemeRegistered` | only logged; failure band with level Information: a log line, which the catalog places in band 1's open range (section 2) |
| AUTHVALIDATION-31101 | AUTHVALIDATION-11502 | `AuthenticationValidationLog.RoutingRegistered` | only logged; failure band with level Information: a log line, which the catalog places in band 1's open range (section 2) |
| CALCULATIONS-21005 | CALCULATIONS-12604 | `CalculationOperationLog.AggregateEmptyValues` | only logged; failure band with level Debug: a log line, which the catalog places in band 1's open range (section 2) |
| ENDPOINTREG-31020 | ENDPOINTREG-11313 | `EndpointRegistrationLog.PipelineComposed` | only logged; failure band with level Information: a log line, which the catalog places in band 1's open range (section 2) |
| ENDPOINTREG-91010 | ENDPOINTREG-11308 | `EndpointRegistrationLog.GroupRegistered` | only logged; failure band with level Information: a log line, which the catalog places in band 1's open range (section 2) |
| ENDPOINTREG-91011 | ENDPOINTREG-11309 | `EndpointRegistrationLog.EndpointRegistered` | only logged; failure band with level Information: a log line, which the catalog places in band 1's open range (section 2) |
| ENDPOINTREG-91012 | ENDPOINTREG-11310 | `EndpointRegistrationLog.EndpointSkipped` | only logged; failure band with level Information: a log line, which the catalog places in band 1's open range (section 2) |
| ENDPOINTS3-31002 | ENDPOINTS3-11592 | `ApiEndpointLog.PipelineNodeOnlyNoBody` | only logged; failure band with level Debug: a log line, which the catalog places in band 1's open range (section 2) |
| EXTIDPROVISIONER-91002 | EXTIDPROVISIONER-11008 | `ExternalIdentityProvisionerLog.NoRuleMatched` | only logged; failure band with level Trace: a log line, which the catalog places in band 1's open range (section 2) |
| EXTIDPROVISIONER-91005 | EXTIDPROVISIONER-11009 | `ExternalIdentityProvisionerLog.AccountProvisioned` | only logged; failure band with level Information: a log line, which the catalog places in band 1's open range (section 2) |
| FLOW-21016 | FLOW-11006 | `FlowDataOptionsLog.Read` | only logged; failure band with level Information: a log line, which the catalog places in band 1's open range (section 2) |
| PIPELINERUN-20992 | PIPELINERUN-11018 | `PipelineRunSchedulerLog.RunWaits` | only logged; failure band with level Debug: a log line, which the catalog places in band 1's open range (section 2) |
| PIPELINERUN-20993 | PIPELINERUN-11019 | `PipelineRunSchedulerLog.RunStarts` | only logged; failure band with level Debug: a log line, which the catalog places in band 1's open range (section 2) |
| SQLEP-20001 | SQLEP-11010 | `TdsEndpointLog.StatementRefused` | only logged; failure band with level Debug: a log line, which the catalog places in band 1's open range (section 2) |
| SQLEP-20002 | SQLEP-11012 | `TdsEndpointLog.ArithmeticOverflowed` | only logged; failure band with level Debug: a log line, which the catalog places in band 1's open range (section 2) |

## One code that had several meanings (FDW-10131)

Each code below was answered for more than one reason. Each reason now has its own code.

| Old code | Reason | New code | Status before | Status after | Message |
|---|---|---|---|---|---|
| DATA-71002 | the target of a command states no data store | DATA-91995 | 502 Dependency | 500 Internal | `ConfigurationGatewayLog.TargetWithoutDataStore` |
| DATA-71002 | a container the command reads is not in the configuration schema | DATA-61963 | 502 Dependency | 500 Configuration | `ConfigurationGatewayLog.ContainerNotDeclared` |
| DATA-71002 | the lookup of the container failed | the code of that failure, for example DATA-31575 | 502 Dependency | the status of that code | |
| DATA-71009 | a command was sent after the transaction ended | DATA-41764 | 502 Dependency | 409 Conflict | `DataGatewayLogger.TransactionEnded` |
| DATA-71009 | the container of a command in a transaction is not declared | DATA-61964 | 502 Dependency | 500 Configuration | `DataGatewayLogger.TransactionContainerNotDeclared` |
| DATA-71009 | the connection did not begin the transaction | DATA-71009 | 502 Dependency | 502 Dependency | `DataGatewayLogger.BeginTransactionFailed` |
| MSSQL-71006 | a unit of work was used after it ended | MSSQL-41014 | 502 Dependency | 409 Conflict | `MsSqlConnectionLogger.UnitOfWorkNoLongerActive` |
| MSSQL-71006 | no translator takes the command | MSSQL-90005 | 502 Dependency | 500 Internal | `MsSqlConnectionLogger.CommandNotSupportedInUnitOfWork` |
| MSSQL-71006 | a translator answered no command | MSSQL-91014 | 502 Dependency | 500 Internal | `MsSqlConnectionLogger.TranslationGaveNoCommand` |
| MSSQL-81001 | the statement ran past its time limit (SQL Server error -2) | MSSQL-111001 | 503 Transient | 504 GatewayTimeout | `MsSqlConnectionLogger.SqlQueryTimeout` |
| MSSQL-81010 | the statement ran past the command timeout of its connection, or of the caller that set one | MSSQL-111010 | 503 Transient | 504 GatewayTimeout | `MsSqlCommandTimeoutLogger.CommandTimedOut` (reference-servicetypes) |
| PGSQL-81010 | the same, on a PostgreSQL connection | PGSQL-111010 | 503 Transient | 504 GatewayTimeout | `PostgreSqlCommandTimeoutLogger.CommandTimedOut` (reference-servicetypes) |
| MSSQL-81001 | a lock was not granted in time (SQL Server error 1222) | MSSQL-81002 | 503 Transient | 503 Transient | `MsSqlConnectionLogger.SqlLockTimeout` |
| SERVICES-61028 | the children of a configuration record could not be loaded | the code of the child's failure | 500 Configuration | the status of that code | `AggregateChildrenUnloaded` is only logged |

## Codes given one meaning (FDW-10131)

| Old code | New code | Status before | Status after | Message or code | Reason |
|---|---|---|---|---|---|
| CONNECTIONS-42800 | CONNECTIONS-91994 | 409 Conflict | 500 Internal | `DocumentStoreLog.CommandNotNarrowable` | the store does not know the command type |
| DATA-91009 | DATA-61965 | 500 Internal | 500 Configuration | `DataSetBuilderLog.JoinBuildFailed` | the join in the data set's definition cannot be built |
| PGSQL-50001 | PGSQL-61004 | 401 Auth | 500 Configuration | `SecretManagerNameMissingCode` | a setting is missing |
| PGSQL-71004 | PGSQL-91005 | 502 Dependency | 500 Internal | `PostgreSqlConnectionLog.NoMapperFound` | a type has no mapper: a fault in the code, as in the SQL Server connection |
| SERVICES-21064 | SERVICES-91719 | 400 Validation | 500 Internal | `DefaultConfigurationProviderLog.SetOwnerKeyRepeated` | stored rows contradict each other; the request was right |
| SERVICES-21065 | SERVICES-91720 | 400 Validation | 500 Internal | `DefaultConfigurationProviderLog.SetChildKeyUnreadable` | stored rows contradict each other; the request was right |
| SERVICES-21066 | SERVICES-91721 | 400 Validation | 500 Internal | `DefaultConfigurationProviderLog.SetChildOrphaned` | stored rows contradict each other; the request was right |
| SESSION-21502 | SESSION-51505 | 400 Validation | 401 Auth | `SessionLog.SessionIdMissing` | no session was presented |
| WORKSPACES-20043 | WORKSPACES-101000 | 400 Validation | 403 Forbidden | `PlacementTenantUnknownCode` | the caller is signed in and acts in no tenant |
| WORKSPACES-20044 | WORKSPACES-101001 | 400 Validation | 403 Forbidden | `PlacementUserUnknownCode` | the caller is signed in and is not a user of the platform |

Two messages that are only logged move as well: FLOW-20912 is FLOW-11018 and FLOW-20913 is FLOW-11019.

## Codes that two different messages shared (FDW-11006)

The message that shipped first keeps the code. The other one has the new code below. The HTTP status of each stays the same.

| Old code | New code | Message with the new code | Message that keeps the old code |
|---|---|---|---|
| DATA-101031 | CONTAINERREAD-101031 | `ContainerReadLog.PathPolicyDenied` | `ConnectionPurposeDeclarationLog.NotForDocumentRecords` |
| MSSQL-21030 | MSSQLTRANSLATOR-21030 | `MsSqlTranslatorLog.JoinTargetNotDeclaredOnce` | `MsSqlInsertTranslatorLog.InvalidDateValue` and the result code `InvalidDateValue` |
| SETTINGS-22902 | INHERITEDSETTING-22902 | `InheritedSettingsLog.WriteRefused` | `HomePagesLog.BodyInvalid` |
| DATA-71101 | CONFIGDATASTORE-71101 | `ConfiguredDataStoreProviderLog.StoreUnreadableInLoad` | `CacheChangeLog.GatewayUnavailable` (only logged) |

These are only written to the log:

| Old code | New code | Message with the new code | Message that keeps the old code |
|---|---|---|---|
| PROJECTS-91000 | PROJECTS-91009 | `OrchestrationNodeOrchestratorLog.OrchestratorException` | `OrchestrationNodeOrchestratorLog.NodeNotRead` (returned to the caller) |
| SERVICES-11060 | DEFAULTPROVIDER-11060 | `DefaultConfigurationProviderLog.MemberRestored` | `ConfigurationRowReaderLog.PageRead` |
| WORKSPACES-11800 | WORKSPACENOTE-11800 | `WorkspaceNoteLog.NoteWritten` | `WorkspacePromotionLog.Judging` |
| WORKSPACES-11801 | WORKSPACENOTE-11801 | `WorkspaceNoteLog.NoteAnswerChanged` | `WorkspacePromotionLog.Refused` |
| WORKSPACES-11802 | WORKSPACENOTE-11802 | `WorkspaceNoteLog.SubjectKindStatesNoLabel` | `WorkspacePromotionLog.Moving` |
| WORKSPACES-11803 | WORKSPACENOTE-11803 | `WorkspaceNoteLog.DiscussionRead` | `WorkspacePromotionLog.Promoted` |

`RESULTCODE-RENUMBERING.tsv` lists numbers, so of these it has only `PROJECTS-91009`.
