# Message Codes that named two messages (FDW-3469, FDW 1.8.0)

A message Code (`{TypeCode}-{EventId}`) names one message. Where two declarations held one Code for different messages, a
reader of a log or an alert keyed on that Code got the wrong one. The same message copied into several classes under one Code
is one message and was left as it is (Mike, 2026-11-09). Only the declaration whose message is not the one the Code kept
moved, and only that declaration: the other methods of its class keep their Codes. The text of every message is unchanged.

- **type code**: the declaration states a TypeCode of its own (`TypeCode = new[] { ... }` on the method) and keeps its EventId.
- **event id**: two different messages of one class shared a Code; the second takes the next free EventId of its category
  (the category, the number divided by 10000, is unchanged, so its status and handling are unchanged).

A consumer that matches on an old Code string must match the new one. The Code the other message kept is unchanged.

250 declarations moved: 233 to a TypeCode of their own, 17 to a new EventId.


## fractaldataworks

| Old Code | New Code | How | Method |
|---|---|---|---|
| AUTHENTICATION-91194 | AUTHENTICATION-91314 | event id | `BindingLog.FirstUseNotRecorded` |
| CMDDATA-20000 | COMMANDEXPANSION-20000 | type code | `CommandExpansionLog.KeyValueMissing` |
| DATA-71004 | DATA-71766 | event id | `ConfigurationGatewayLog.ConnectionTypeNotRegistered` |
| DATA-11014 | DATA-11968 | event id | `ConfigurationGatewayLog.RegisteredWithConnectionType` |
| DATA-61024 | CONFIGGATEWAYPRO-61024 | type code | `ConfigurationGatewayProviderLog.ConnectionDeclaresNoKind` |
| DATA-61025 | CONFIGGATEWAYPRO-61025 | type code | `ConfigurationGatewayProviderLog.ConnectionKindNotRegistered` |
| DATA-11014 | CONFIGGATEWAYPRO-11014 | type code | `ConfigurationGatewayProviderLog.GatewayRegistered` |
| CONNECTIONS-20001 | CONNENDPOINT-20001 | type code | `ConnectionEndpointBehaviorLog.ConfigurationInvalid` |
| CONNECTIONS-60003 | CONNENDPOINT-60003 | type code | `ConnectionEndpointBehaviorLog.ConfigurationTypeNotBindable` |
| CONNECTIONS-90002 | CONNENDPOINT-90002 | type code | `ConnectionEndpointBehaviorLog.ProjectionFailed` |
| CONNECTIONS-90003 | CONNHEALTHSVC-90003 | type code | `ConnectionHealthServiceLog.QueryAllCurrentFailed` |
| CONNECTIONS-90002 | CONNHEALTHSVC-90002 | type code | `ConnectionHealthServiceLog.QueryHistoryFailed` |
| CONNECTIONS-90001 | CONNHEALTHSVC-90001 | type code | `ConnectionHealthServiceLog.RecordHealthCheckFailed` |
| ABSTRACTIONS6-11004 | CONNECTIONLIMIT-11004 | type code | `ConnectionLimitLog.DailyCountersReset` |
| ABSTRACTIONS6-11003 | CONNECTIONLIMIT-11003 | type code | `ConnectionLimitLog.NoLimitsConfigured` |
| ABSTRACTIONS6-11005 | CONNECTIONLIMIT-11005 | type code | `ConnectionLimitLog.ResetJobCancelledDuringShutdown` |
| CONNECTIONS-90001 | CONNHEALTH-90001 | type code | `ConnectionsHealthLog.AllConnectionsLoadFailed` |
| DATA-71004 | CONTAINERDETAIL-71004 | type code | `DataContainerDetailLoaderLog.LoadFieldsFailed` |
| DATA-11021 | CONTAINERDETAIL-11021 | type code | `DataContainerDetailLoaderLog.LoadFieldsStarted` |
| DATA-91003 | DATAGATEWAY-91003 | type code | `DataGatewayLogger.CalculatedFieldFailed` |
| DATA-61014 | DATAGATEWAY-61014 | type code | `DataGatewayLogger.FederationStrategyMissing` |
| DATAENDPOINTS-21001 | DATAVIEWQUERY-21001 | type code | `DataQueryLog.ViewFilterInvalid` |
| DATA-91008 | DATASETBUILDER-91008 | type code | `DataSetBuilderLog.SourceResolutionFailed` |
| DATA-71019 | DATASETPROVIDER-71019 | type code | `DataSetProviderLog.CfgDataSetLoadFailed` |
| DATA-11000 | DATASETRESOLVER-11000 | type code | `DataSetResolverLog.Resolved` |
| DATAENDPOINTS-21002 | DATASETSAMPLE-21002 | type code | `DataSetSampleEndpointLog.SampleUnknownField` |
| DATAENDPOINTS-41000 | STOREENDPOINT-41000 | type code | `DataStoreEndpointLog.ContainerAlreadyExists` |
| DATAENDPOINTS-21002 | STOREENDPOINT-21002 | type code | `DataStoreEndpointLog.ForeignKeyReferenceMissing` |
| DATA-21007 | DATASTOREPROV-21007 | type code | `DataStoreProviderLog.LoadSkippedEmptyName` |
| DATA-61015 | DATASTOREPROV-61015 | type code | `DataStoreProviderLog.NoFactoryRegistered` |
| DATA-61020 | DATASTORETYPES-61020 | type code | `DataStoreTypesLog.DataStoreMissingImplementation` |
| DATA-71006 | DBRESETWATCHER-71006 | type code | `DatabaseResetWatcherLog.AskFailed` |
| DATA-10001 | DATA-11964 | event id | `DatabaseResetWatcherLog.CannotTell` |
| DATA-10001 | DATA-11963 | event id | `DatabaseResetWatcherLog.FirstLook` |
| DATA-10001 | DATA-11962 | event id | `DatabaseResetWatcherLog.NoCache` |
| DATA-10001 | DATA-11966 | event id | `DatabaseResetWatcherLog.Reachable` |
| DATA-10001 | DATA-11965 | event id | `DatabaseResetWatcherLog.Reset` |
| DATA-10001 | DBRESETWATCHER-10001 | type code | `DatabaseResetWatcherLog.Started` |
| DATA-10001 | DATA-11967 | event id | `DatabaseResetWatcherLog.Stopped` |
| DATA-71005 | DBRESETWATCHER-71005 | type code | `DatabaseResetWatcherLog.Unreachable` |
| ENDPOINTS3-11014 | DATAFLOWGRAPH-11014 | type code | `DataflowGraphConfigurationProviderLog.LoadTrace` |
| ENDPOINTS3-11015 | DATAFLOWGRAPH-11015 | type code | `DataflowGraphConfigurationProviderLog.Loaded` |
| ENDPOINTS3-31002 | DATAFLOWGRAPH-31002 | type code | `DataflowGraphConfigurationProviderLog.PipelineNotFound` |
| SERVICES-61030 | SERVICES-61089 | event id | `DefaultConfigurationProviderLog.CountReturnedNoResult` |
| SERVICES-61002 | SERVICES-61087 | event id | `DefaultConfigurationProviderLog.NoTypedProviderForImplementation` |
| DATA-61021 | DATADISCOVERY-61021 | type code | `DiscoveryLog.AutoDiscoveryNotSupported` |
| DATAENDPOINTS-11015 | FIELDMAPENDPOINT-11015 | type code | `FieldMappingTransformationEndpointLog.ListingTransforms` |
| FLOW-20936 | FLOWSCRIPT-20936 | type code | `FlowScriptLog.FailureCarriedNoCodedMessage` |
| FLOW-20001 | FLOWGRAPH-20001 | type code | `GraphLog.FieldConversionInvalid` |
| RCMD-10002 | GUIDEIMPLTRANS-10002 | type code | `GuideImplementationTranslatorLog.Resolved` |
| RCMD-10001 | GUIDEIMPLTRANS-10001 | type code | `GuideImplementationTranslatorLog.Resolving` |
| RCMD-10002 | GUIDETARGETRES-10002 | type code | `GuideTargetResolverLog.ResolvingProject` |
| RCMD-10001 | GUIDETARGETRES-10001 | type code | `GuideTargetResolverLog.ResolvingType` |
| RCMD-10002 | GUIDELOADER-10002 | type code | `ImplementationGuideLoaderLog.Read` |
| RCMD-10001 | GUIDELOADER-10001 | type code | `ImplementationGuideLoaderLog.Reading` |
| RCMD-21007 | MOVENAMESPACE-21007 | type code | `MoveNamespaceTranslatorLog.NamespaceRequired` |
| RCMD-41001 | MOVEPROJECTS-41001 | type code | `MoveProjectsTranslatorLog.TargetSameAsCurrent` |
| MSSQL-20001 | MSSQLCONNECTION-20001 | type code | `MsSqlConnectionLogger.SessionContextInputInvalid` |
| MSSQL-11032 | MSSQLSTOREBUILD-11032 | type code | `MsSqlDataStoreBuilderLog.ContainerSubtypeChosen` |
| MSSQL-11034 | MSSQLSTOREBUILD-11034 | type code | `MsSqlDataStoreBuilderLog.FieldNativeTypeResolved` |
| MSSQL-11033 | MSSQLSTOREBUILD-11033 | type code | `MsSqlDataStoreBuilderLog.FieldsResolved` |
| MSSQL-71022 | MSSQLSCHEMACMD-71022 | type code | `MsSqlSchemaCommandsLog.SchemaDiscoveryFailed` |
| MSSQL-21006 | MSSQLSCHEMADISC-21006 | type code | `MsSqlSchemaDiscoveryLog.DataStoreNull` |
| MSSQL-21001 | MSSQLTRANSLATOR-21001 | type code | `MsSqlTranslatorLog.ContainerNotDataContainer` |
| ENDPOINTS3-31003 | OPSENDPOINT-31003 | type code | `OperationsEndpointLog.AgentActionNotFound` |
| ENDPOINTS3-11017 | OPSENDPOINT-11017 | type code | `OperationsEndpointLog.AgentActionsListed` |
| ENDPOINTS3-91002 | OPSENDPOINT-91002 | type code | `OperationsEndpointLog.ListAgentActionsFailed` |
| ENDPOINTS3-11016 | OPSENDPOINT-11016 | type code | `OperationsEndpointLog.ListingAgentActions` |
| ENDPOINTS3-11019 | OPSENDPOINT-11019 | type code | `OperationsEndpointLog.ReviewingAgentAction` |
| PGSQL-71005 | PGSQLDISCOVERY-71005 | type code | `PostgreSqlSchemaDiscoveryLog.ConnectionFailed` |
| PGSQL-11018 | PGSQLDISCOVERY-11018 | type code | `PostgreSqlSchemaDiscoveryLog.ContainerDiscovered` |
| PGSQL-71006 | PGSQLDISCOVERY-71006 | type code | `PostgreSqlSchemaDiscoveryLog.ContainerDiscoveryFailed` |
| PGSQL-11020 | PGSQLDISCOVERY-11020 | type code | `PostgreSqlSchemaDiscoveryLog.ContainerDiscoveryStarted` |
| PGSQL-11021 | PGSQLDISCOVERY-11021 | type code | `PostgreSqlSchemaDiscoveryLog.ContainersRegisteredFromDiscovery` |
| PGSQL-11022 | PGSQLDISCOVERY-11022 | type code | `PostgreSqlSchemaDiscoveryLog.ForeignKeysDiscovered` |
| PGSQL-71008 | PGSQLDISCOVERY-71008 | type code | `PostgreSqlSchemaDiscoveryLog.SchemaAutoDiscoveryFailed` |
| PGSQL-11023 | PGSQLDISCOVERY-11023 | type code | `PostgreSqlSchemaDiscoveryLog.SchemaAutoDiscoveryStarted` |
| PGSQL-11019 | PGSQLDISCOVERY-11019 | type code | `PostgreSqlSchemaDiscoveryLog.SchemaDiscoveryCompleted` |
| PGSQL-71009 | PGSQLDISCOVERY-71009 | type code | `PostgreSqlSchemaDiscoveryLog.SchemaDiscoveryException` |
| PGSQL-71004 | PGSQLDISCOVERY-71004 | type code | `PostgreSqlSchemaDiscoveryLog.SchemaDiscoveryFailed` |
| PGSQL-11016 | PGSQLDISCOVERY-11016 | type code | `PostgreSqlSchemaDiscoveryLog.SchemaDiscoveryStarted` |
| PGSQL-11017 | PGSQLDISCOVERY-11017 | type code | `PostgreSqlSchemaDiscoveryLog.SchemasDiscovered` |
| PROJECTS-91004 | PROJORCHESTRATOR-91004 | type code | `ProjectOrchestratorLog.ProjectOrchestratorException` |
| PROJECTS-91005 | PROJORCHESTRATOR-91005 | type code | `ProjectOrchestratorLog.StageExecutionFailed` |
| PROJECTS-91007 | PROJORCHESTRATOR-91007 | type code | `ProjectOrchestratorLog.StageFailed` |
| PROJECTS-91006 | PROJORCHESTRATOR-91006 | type code | `ProjectOrchestratorLog.StepExecutionFailed` |
| AUTHENTICATION-91290 | REDIRECTADDRESS-91290 | type code | `RedirectAddressLog.RequestUnavailable` |
| REST-11009 | RESTIMPORTER-11009 | type code | `RestImporterLogger.ODataEntitySetParsed` |
| REST-11007 | RESTIMPORTER-11007 | type code | `RestImporterLogger.ODataImportCompleted` |
| REST-11006 | RESTIMPORTER-11006 | type code | `RestImporterLogger.ODataImportStarted` |
| REST-11008 | RESTIMPORTER-11008 | type code | `RestImporterLogger.ODataMetadataFetched` |
| REST-91000 | RESTIMPORTER-91000 | type code | `RestImporterLogger.ODataParsingFailed` |
| REST-11004 | RESTIMPORTER-11004 | type code | `RestImporterLogger.OpenApiEndpointExcluded` |
| REST-11003 | RESTIMPORTER-11003 | type code | `RestImporterLogger.OpenApiEndpointParsed` |
| REST-11002 | RESTIMPORTER-11002 | type code | `RestImporterLogger.OpenApiFetched` |
| REST-11001 | RESTIMPORTER-11001 | type code | `RestImporterLogger.OpenApiImportCompleted` |
| REST-11000 | RESTIMPORTER-11000 | type code | `RestImporterLogger.OpenApiImportStarted` |
| REST-11005 | RESTIMPORTER-11005 | type code | `RestImporterLogger.OpenApiMaxEndpointsReached` |
| REST-91001 | RESTIMPORTER-91001 | type code | `RestImporterLogger.OpenApiParsingFailed` |
| SQL-70001 | RESTORESNAPSHOT-70001 | type code | `RestoreSnapshotTranslatorLog.RestoreFailed` |
| RCMD-40000 | REVERTBASELINE-40000 | type code | `RevertToBaselineTranslatorLog.NoBaselineSet` |
| AUTHORIZATION-61000 | ROLECONFIGPROV-61000 | type code | `RoleConfigurationProviderLog.GatewayNotInitialized` |
| AUTHORIZATION-11012 | ROLECONFIGPROV-11012 | type code | `RoleConfigurationProviderLog.LoadingPermissions` |
| AUTHORIZATION-71005 | ROLECONFIGPROV-71005 | type code | `RoleConfigurationProviderLog.PermissionQueryFailed` |
| AUTHORIZATION-71007 | ROLECONFIGPROV-71007 | type code | `RoleConfigurationProviderLog.RolesQueryFailed` |
| ENDPOINTS10-11001 | SCHEDPROXY-11001 | type code | `ScheduleProxyEndpointLog.ProxyResponse` |
| CONNECTIONS-90001 | SCRIPTEDCOMMANDS-90001 | type code | `ScriptedCommandsLog.NotRead` |
| CONNECTIONS-20001 | SCRIPTEDCOMMANDS-20001 | type code | `ScriptedCommandsLog.Refused` |
| CONNECTIONS-20001 | SCRIPTEDROWS-20001 | type code | `ScriptedRowsLog.ColumnRepeated` |
| CONNECTIONS-20002 | SCRIPTEDROWS-20002 | type code | `ScriptedRowsLog.TooManyRows` |
| CONNECTIONS-71006 | SVCCONNPROVIDER-71006 | type code | `ServiceConnectionProviderLog.DisposeConnectionFailed` |
| CONNECTIONS-11017 | SVCCONNPROVIDER-11017 | type code | `ServiceConnectionProviderLog.Registering` |
| SERVICES-91004 | SERVICESFACTORY-91004 | type code | `ServiceFactoryLogger.CreateServiceError` |
| SERVICES-11016 | SERVICESFACTORY-11016 | type code | `ServiceFactoryLogger.CreatingFactoryInstance` |
| SERVICES-11013 | SERVICESFACTORY-11013 | type code | `ServiceFactoryLogger.CreatingService` |
| SERVICES-11015 | SERVICESFACTORY-11015 | type code | `ServiceFactoryLogger.FactoryRetrievedFromContainer` |
| SERVICES-91003 | SERVICESFACTORY-91003 | type code | `ServiceFactoryLogger.ServiceCreationFailed` |
| SERVICES-11021 | SERVICESSERVICE-11021 | type code | `ServiceLogger.ConfigurationLookupByIdMissed` |
| SERVICES-30000 | SERVICESSERVICE-30000 | type code | `ServiceLogger.ConfigurationNotFound` |
| SERVICES-61006 | SERVICESSERVICE-61006 | type code | `ServiceLogger.FactoryLookupMiss` |
| SERVICES-61005 | SERVICES-61088 | event id | `ServiceLogger.FactoryTypeUnresolvable` |
| SERVICES-11018 | SERVICESSERVICE-11018 | type code | `ServiceLogger.FastGenericServiceCreated` |
| SERVICES-91005 | SERVICESSERVICE-91005 | type code | `ServiceLogger.FastGenericServiceCreationFailed` |
| SERVICES-11024 | SERVICESSERVICE-11024 | type code | `ServiceLogger.GettingServiceById` |
| SERVICES-11023 | SERVICESSERVICE-11023 | type code | `ServiceLogger.GettingServiceByName` |
| SERVICES-11022 | SERVICESSERVICE-11022 | type code | `ServiceLogger.ProviderConfigurationRegistered` |
| SERVICES-11020 | SERVICESSERVICE-11020 | type code | `ServiceLogger.ProviderFactoryRegistered` |
| SERVICES-61007 | SERVICESSERVICE-61007 | type code | `ServiceLogger.ProviderFactoryRegistryEmpty` |
| SERVICES-11019 | SERVICESSERVICE-11019 | type code | `ServiceLogger.ServiceStarted` |
| SERVICES-91006 | SERVICESSERVICE-91006 | type code | `ServiceLogger.ServiceTypeCastFailed` |
| SERVICES-11017 | SERVICESSERVICE-11017 | type code | `ServiceLogger.ValidatingServiceConfiguration` |
| ABSTRACTIONS3-61012 | ABSTRACTIONS3-62012 | event id | `ServiceTypeLog.OptionPhaseFailed` |
| ABSTRACTIONS3-11059 | ABSTRACTIONS3-11071 | event id | `ServiceTypeLog.OptionPhaseSucceeded` |
| ABSTRACTIONS3-61013 | ABSTRACTIONS3-62013 | event id | `ServiceTypeLog.PhaseBodyNull` |
| ABSTRACTIONS3-11058 | ABSTRACTIONS3-11070 | event id | `ServiceTypeLog.PhaseSegmentRunning` |
| ABSTRACTIONS3-61000 | SERVICETYPE-61000 | type code | `ServiceTypeLog.RegistrationFailed` |
| DATAENDPOINTS-31005 | STANDINENDPOINT-31005 | type code | `StandInEndpointLog.FieldNotFound` |
| FDW-60001 | TUISTARTUP-60001 | type code | `TuiStartupLog.MenuThemeNotConfigured` |

## reference-scheduler

| Old Code | New Code | How | Method |
|---|---|---|---|
| FDW-11010 | SCHEDSTARTUP-11010 | type code | `StartupLog.PlatformPhaseFailed` |
| FDW-11011 | SCHEDSTARTUP-11011 | type code | `StartupLog.PlatformPhaseFailedWithoutMessage` |

## reference-servicetypes

| Old Code | New Code | How | Method |
|---|---|---|---|
| SQL-11000 | SQLAGENTKEY-11000 | type code | `AgentKeyLog.KeyCreated` |
| SQL-11001 | SQLAGENTKEY-11001 | type code | `AgentKeyLog.KeyDeleted` |
| SQL-31000 | SQLAGENTKEY-31000 | type code | `AgentKeyLog.KeyNotFound` |
| SQL-11002 | SQLAGENTKEY-11002 | type code | `AgentKeyLog.KeyValidated` |
| SQL-21001 | SQLAGENTKEY-21001 | type code | `AgentKeyLog.LastUsedNotRecorded` |
| SQL-21000 | SQLAGENTKEY-21000 | type code | `AgentKeyLog.ValidatingKey` |
| FDW-30001 | AUTHAPI-30001 | type code | `ApiLog.ResourceNotFound` |
| FDW-90001 | AUTHENDPOINTS-90001 | type code | `AuthenticationLog.RedeemPasswordLinkRedeemedReturnedNothing` |
| FDW-90002 | AUTHENDPOINTS-90002 | type code | `AuthenticationLog.SignInFlowAuthorityUnreadable` |
| FDW-90003 | AUTHENDPOINTS-90003 | type code | `AuthenticationLog.SignInFlowSessionServiceUnreadable` |
| AUTHENTICATION-91302 | SIGNINMETHOD-91302 | type code | `AuthorizeSignInMethodLog.Admitted` |
| SQL-21000 | CREDENTIALVAULT-21000 | type code | `CredentialVaultLog.DerivedHashMissing` |
| SQL-31001 | CREDENTIALVAULT-31001 | type code | `CredentialVaultLog.NoCurrentSecretToDisable` |
| SQL-11004 | CREDENTIALVAULT-11004 | type code | `CredentialVaultLog.NoSecretOnFile` |
| SQL-11006 | CREDENTIALVAULT-11006 | type code | `CredentialVaultLog.SecretChanged` |
| SQL-11005 | CREDENTIALVAULT-11005 | type code | `CredentialVaultLog.SecretCreated` |
| SQL-11007 | CREDENTIALVAULT-11007 | type code | `CredentialVaultLog.SecretDisabled` |
| SQL-11003 | CREDENTIALVAULT-11003 | type code | `CredentialVaultLog.ValidateCompleted` |
| SQL-11002 | CREDENTIALVAULT-11002 | type code | `CredentialVaultLog.ValidateStarted` |
| FDW-30001 | DATASETQUERY-30001 | type code | `DataSetQueryLog.QueryDataSetQuerydatasetNotFound` |
| FDW-30001 | DATASTORE-30001 | type code | `DataStoreLog.AddDataStorePathDatastorepathNotFound` |
| FDW-20001 | DATASTORE-20001 | type code | `DataStoreLog.ConnectionNameRequired` |
| FDW-90001 | DATASTORE-90001 | type code | `DataStoreLog.SearchDataSetSourceDataSetsReturnedNothing` |
| FDW-62001 | EMPTYBODYHOST-62001 | type code | `EmptyBodyHostLog.ConfigurationNotEmptyBody` |
| FDW-90002 | ETLSERVER-90002 | type code | `EtlServerLog.ApprovalHoldFailed` |
| FDW-90003 | ETLSERVER-90003 | type code | `EtlServerLog.ExecutionRecordCreateFailed` |
| FDW-30001 | ETLSERVER-30001 | type code | `EtlServerLog.GetJobStatusJobstatusNotFound` |
| FDW-90001 | ETLSERVER-90001 | type code | `EtlServerLog.PipelineApprovalHoldFailed` |
| FDW-40001 | ETLSERVER-40001 | type code | `EtlServerLog.PipelineHoldRefused` |
| FDW-30002 | ETLSERVER-30002 | type code | `EtlServerLog.PipelineNotFoundForTriggerWithReason` |
| FDW-20001 | ETLSERVER-20001 | type code | `EtlServerLog.UnifiedTriggerEitherIdOrNameMust` |
| FDW-20001 | EXECUTION-20001 | type code | `ExecutionLog.ExecutionNotAProjectRun` |
| FDW-90002 | EXECUTION-90002 | type code | `ExecutionLog.PipelineRunHoldLost` |
| FDW-90001 | EXECUTION-90001 | type code | `ExecutionLog.ProjectRunIncomplete` |
| FS-11010 | FSRECORDCONN-11010 | type code | `FileSystemRecordConnectorLog.ReadingRecords` |
| FS-11011 | FSRECORDCONN-11011 | type code | `FileSystemRecordConnectorLog.WritingRecords` |
| FDW-62002 | FOREIGNAUTHORITY-62002 | type code | `ForeignAuthorityLog.NoneDeclared` |
| FDW-62001 | FOREIGNAUTHORITY-62001 | type code | `ForeignAuthorityLog.Read` |
| FDW-62001 | FORWARDEDHOST-62001 | type code | `ForwardedHeadersHostLog.ConfigurationNotForwardedHeaders` |
| MSSQL-21005 | MSSQLFACTORY-21005 | type code | `MsSqlConnectionFactoryLogger.AuthenticationTypeNotSpecified` |
| MSSQL-21009 | MSSQLFACTORY-21009 | type code | `MsSqlConnectionFactoryLogger.AuthenticationTypeUnknown` |
| MSSQL-11014 | MSSQLFACTORY-11014 | type code | `MsSqlConnectionFactoryLogger.BuiltWithoutSecretManager` |
| MSSQL-21000 | MSSQLFACTORY-21000 | type code | `MsSqlConnectionFactoryLogger.ConfigurationNull` |
| MSSQL-21002 | MSSQLFACTORY-21002 | type code | `MsSqlConnectionFactoryLogger.ConnectionNameMissing` |
| MSSQL-21002 | MSSQL-22014 | event id | `MsSqlConnectionFactoryLogger.ContextNull` |
| MSSQL-21001 | MSSQLFACTORY-21001 | type code | `MsSqlConnectionFactoryLogger.InvalidConfigurationType` |
| MSSQL-21007 | MSSQLFACTORY-21007 | type code | `MsSqlConnectionFactoryLogger.SecretManagerMismatch` |
| MSSQL-21006 | MSSQLFACTORY-21006 | type code | `MsSqlConnectionFactoryLogger.SecretManagerRequiredButNotProvided` |
| MSSQL-11015 | MSSQLFACTORY-11015 | type code | `MsSqlConnectionFactoryLogger.SecretResolvedFromManager` |
| MSSQL-21008 | MSSQLFACTORY-21008 | type code | `MsSqlConnectionFactoryLogger.ServerNotSpecified` |
| MSSQL-91000 | MSSQLFACTORY-91000 | type code | `MsSqlConnectionFactoryLogger.UnexpectedConnectionType` |
| MSSQL-21004 | MSSQLFACTORY-21004 | type code | `MsSqlConnectionFactoryLogger.UnsupportedAuthenticationType` |
| MSSQL-21003 | MSSQLFACTORY-21003 | type code | `MsSqlConnectionFactoryLogger.UnsupportedConnectionType` |
| MSSQL-12010 | MSSQLSPATIAL-12010 | type code | `MsSqlSpatialLogger.SpatialValueParsed` |
| FDW-90006 | NFL-90006 | type code | `NflLog.CreatePlayerReturnedNothing` |
| FDW-90005 | NFL-90005 | type code | `NflLog.DeletePlayerReturnedNothing` |
| FDW-90002 | NFL-90002 | type code | `NflLog.DeleteStatReturnedNothing` |
| FDW-90004 | NFL-90004 | type code | `NflLog.GetTeamRosterReturnedNothing` |
| FDW-90001 | NFL-90001 | type code | `NflLog.ListStandingsReturnedNothing` |
| FDW-30001 | NFL-30001 | type code | `NflLog.RetirePlayerNotFound2` |
| FDW-90003 | NFL-90003 | type code | `NflLog.RetirePlayerReturnedNothing` |
| FDW-30002 | NFL-30002 | type code | `NflLog.TransferPlayerNotFound2` |
| FDW-30003 | NODE-30003 | type code | `NodeLog.DeleteOrchestrationNodeNotFound` |
| FDW-90002 | NODE-90002 | type code | `NodeLog.GetNodeResolvedToOtherType` |
| FDW-30002 | NODE-30002 | type code | `NodeLog.GetOrchestrationNodeOrchestrationnodeNotFound` |
| FDW-90001 | NODE-90001 | type code | `NodeLog.ListRootOrchestrationNodesResultReturnedNothing` |
| FDW-90003 | NODE-90003 | type code | `NodeLog.UpdateNodeResolvedToOtherType` |
| FDW-30001 | NODE-30001 | type code | `NodeLog.UpdateOrchestrationNodeOrchestrationnodeNotFound` |
| FDW-62007 | OIDCAUTHORITY-62007 | type code | `OidcAuthorityLog.AlgorithmsMissing` |
| FDW-62003 | OIDCAUTHORITY-62003 | type code | `OidcAuthorityLog.Ambiguous` |
| FDW-62006 | OIDCAUTHORITY-62006 | type code | `OidcAuthorityLog.AudiencesMissing` |
| FDW-62004 | OIDCAUTHORITY-62004 | type code | `OidcAuthorityLog.IssuerMissing` |
| FDW-62005 | OIDCAUTHORITY-62005 | type code | `OidcAuthorityLog.JwksUriUnusable` |
| FDW-62008 | OIDCAUTHORITY-62008 | type code | `OidcAuthorityLog.MethodsMissing` |
| FDW-62002 | OIDCAUTHORITY-62002 | type code | `OidcAuthorityLog.NoneDeclared` |
| FDW-62001 | OIDCAUTHORITY-62001 | type code | `OidcAuthorityLog.Read` |
| AUTHENTICATION-11011 | OIDC-11011 | type code | `OidcLog.ClientSecretResolved` |
| FDW-60001 | OPENTELEMETRY-60001 | type code | `OpenTelemetryLog.TelemetryRowNotConfigured` |
| SQL-11010 | SQLPASSWORDLINK-11010 | type code | `PasswordLinkLog.LinkCreated` |
| SQL-11011 | SQLPASSWORDLINK-11011 | type code | `PasswordLinkLog.LinkRedeemed` |
| SQL-11008 | SQLPAT-11008 | type code | `PersonalAccessTokenLog.TokenCreated` |
| SQL-31002 | SQLPAT-31002 | type code | `PersonalAccessTokenLog.TokenNotFound` |
| SQL-11009 | SQLPAT-11009 | type code | `PersonalAccessTokenLog.TokenRevoked` |
| FDW-60002 | PIPELINE-60002 | type code | `PipelineLog.EngineNotWired` |
| FDW-90003 | PROJECT-90003 | type code | `ProjectLog.CreateProjectProjectNotMappable` |
| FDW-30003 | PROJECT-30003 | type code | `ProjectLog.DeleteProjectNotFound` |
| FDW-30001 | PROJECT-30001 | type code | `ProjectLog.GetProjectProjectNotFound` |
| FDW-90002 | PROJECT-90002 | type code | `ProjectLog.GetProjectProjectNotMappable` |
| FDW-90004 | PROJECT-90004 | type code | `ProjectLog.ListProjectsProjectNotMappable` |
| FDW-90001 | PROJECT-90001 | type code | `ProjectLog.ListProjectsResultReturnedNothing` |
| FDW-30002 | PROJECT-30002 | type code | `ProjectLog.UpdateProjectProjectNotFound` |
| FDW-30001 | PROXY-30001 | type code | `ProxyLog.GetScheduleProxyScheduleproxyNotFound` |
| FDW-30002 | PROXY-30002 | type code | `ProxyLog.ToggleScheduleProxyTogglescheduleproxyNotFound` |
| AUTHENTICATION-91260 | RESOLVEPRINCIPAL-91260 | type code | `ResolvePrincipalLog.PrincipalProvisioned` |
| AUTHENTICATION-91261 | RESOLVEPRINCIPAL-91261 | type code | `ResolvePrincipalLog.ProvisionerNotResolved` |
| FDW-62001 | BUFFERINGHOST-62001 | type code | `ResponseBufferingHostLog.ConfigurationNotResponseBuffering` |
| FDW-62001 | SECHEADERSHOST-62001 | type code | `SecurityHeadersHostLog.ConfigurationNotSecurityHeaders` |
| FDW-62002 | SERILOGFACTORY-62002 | type code | `SerilogLoggingFactoryLogger.BuildingPipeline` |
| FDW-62001 | SERILOGFACTORY-62001 | type code | `SerilogLoggingFactoryLogger.ConfigurationNull` |
| FDW-62004 | SERILOGFACTORY-62004 | type code | `SerilogLoggingFactoryLogger.MinimumLevelNotRecognised` |
| FDW-62005 | SERILOGFACTORY-62005 | type code | `SerilogLoggingFactoryLogger.OverrideLevelNotRecognised` |
| FDW-62003 | SERILOGFACTORY-62003 | type code | `SerilogLoggingFactoryLogger.PipelineBuilt` |
| FDW-90001 | SERILOGLOGGING-90001 | type code | `SerilogLoggingLog.LoggerNotBuiltFromRow` |
| FDW-60001 | SERILOGLOGGING-60001 | type code | `SerilogLoggingLog.LoggingRowNotConfigured` |
| FDW-50001 | TENANT-50001 | type code | `TenantLog.ClearDefaultOrganizationNotSignedIn` |
| FDW-30001 | TENANT-30001 | type code | `TenantLog.GetUserMembershipsUsermembershipsNotFound` |
| FDW-50002 | TENANT-50002 | type code | `TenantLog.SetDefaultOrganizationNotSignedIn` |
| FDW-90001 | TENANT-90001 | type code | `TenantLog.SetDefaultTenantMembershipsReturnedNothing` |
| FDW-90002 | TENANT-90002 | type code | `TenantLog.TenantSwitchNotIssued` |
| FDW-50001 | WEBHOOKCALL-50001 | type code | `WebhookCallLog.WebhookTriggerNotSignedIn` |
