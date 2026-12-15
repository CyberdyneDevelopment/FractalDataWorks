CREATE TABLE data.DataSetSource
    (
         RowId                       INT IDENTITY(1,1) NOT NULL
        ,Id                          UNIQUEIDENTIFIER   NOT NULL
        ,SimpleDataSetConfigurationRowId  INT  NULL
        ,CompoundDataSetConfigurationRowId  INT  NULL
        ,FederatedDataSetConfigurationRowId  INT  NULL
        ,SourceName                  VARCHAR(200)      NOT NULL
        ,DataStoreName               VARCHAR(200)      NOT NULL
        ,ConnectionName              VARCHAR(200)      NULL
        ,ContainerId                 UNIQUEIDENTIFIER   NULL
        ,ConnectionType              VARCHAR(100)      NOT NULL
        ,SourceKind                  VARCHAR(50)       NOT NULL
        ,IsPrimary                   BIT                NOT NULL
        ,Priority                    INT                NOT NULL
        ,SupportsPredicatePushdown   BIT                NOT NULL
        -- PathValue, not Path: the POCO property backing this column would shadow System.IO.Path
        -- inside its own type, so Path.Combine(...) there resolves to a string and fails to compile.
        ,PathValue                   VARCHAR(200)      NOT NULL
        ,ContainerName               VARCHAR(200)      NOT NULL
        ,HttpEndpoint                VARCHAR(500)      NULL
        ,HttpMethod                  VARCHAR(10)       NULL
        ,FilePath                    VARCHAR(500)      NULL
        ,FileFormat                  VARCHAR(50)       NULL
        ,MapperTypeName              VARCHAR(100)      NULL
        ,RecordSelector              VARCHAR(500)      NULL
        ,SourceDataSetId             UNIQUEIDENTIFIER   NULL
        ,SourceDataSetName           VARCHAR(256)      NULL
        ,TenantId                    UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId           UNIQUEIDENTIFIER   NULL
        ,IsCurrent                   BIT                NOT NULL DEFAULT 1
        ,IsDeleted                   BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate               DATETIMEOFFSET     NULL
        ,CreateDate                  DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                    VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf            VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate                  DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                    VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf            VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_DataSetSource_SimpleDataSetConfiguration FOREIGN KEY (SimpleDataSetConfigurationRowId) REFERENCES data.SimpleDataSetConfiguration(RowId)
        ,CONSTRAINT FK_DataSetSource_CompoundDataSetConfiguration FOREIGN KEY (CompoundDataSetConfigurationRowId) REFERENCES data.CompoundDataSetConfiguration(RowId)
        ,CONSTRAINT FK_DataSetSource_FederatedDataSetConfiguration FOREIGN KEY (FederatedDataSetConfigurationRowId) REFERENCES data.FederatedDataSetConfiguration(RowId)
        ,CONSTRAINT CK_DataSetSource_Owner CHECK ((CASE WHEN SimpleDataSetConfigurationRowId IS NULL THEN 0 ELSE 1 END + CASE WHEN CompoundDataSetConfigurationRowId IS NULL THEN 0 ELSE 1 END + CASE WHEN FederatedDataSetConfigurationRowId IS NULL THEN 0 ELSE 1 END) = 1)
        ,CONSTRAINT PK_DataSetSource PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by SimpleDataSetConfigurationRowId under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_DataSetSource_SimpleDataSetConfigurationRowId
    ON data.DataSetSource(SimpleDataSetConfigurationRowId);
GO

-- FDW-9487: the configuration providers read this table by CompoundDataSetConfigurationRowId under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_DataSetSource_CompoundDataSetConfigurationRowId
    ON data.DataSetSource(CompoundDataSetConfigurationRowId);
GO

-- FDW-9487: the configuration providers read this table by FederatedDataSetConfigurationRowId under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_DataSetSource_FederatedDataSetConfigurationRowId
    ON data.DataSetSource(FederatedDataSetConfigurationRowId);
GO

CREATE INDEX IX_DataSetSource_DataSetId_Simple
    ON data.DataSetSource(SimpleDataSetConfigurationRowId)
    WHERE SimpleDataSetConfigurationRowId IS NOT NULL;
GO
CREATE INDEX IX_DataSetSource_DataSetId_Compound
    ON data.DataSetSource(CompoundDataSetConfigurationRowId)
    WHERE CompoundDataSetConfigurationRowId IS NOT NULL;
GO
CREATE INDEX IX_DataSetSource_DataSetId_Federated
    ON data.DataSetSource(FederatedDataSetConfigurationRowId)
    WHERE FederatedDataSetConfigurationRowId IS NOT NULL;
GO

CREATE INDEX IX_DataSetSource_DataStoreName
    ON data.DataSetSource(DataStoreName);
GO

CREATE INDEX IX_DataSetSource_Id
    ON data.DataSetSource(Id);
GO

CREATE INDEX IX_DataSetSource_IsCurrent
    ON data.DataSetSource(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_DataSetSource_IsDeleted
    ON data.DataSetSource(IsDeleted);
GO

CREATE UNIQUE INDEX UX_DataSetSource_Id_Current
    ON data.DataSetSource(Id)
    WHERE IsCurrent = 1;
GO

CREATE UNIQUE INDEX UX_DataSetSource_DataSetId_SourceName_Current_Simple
    ON data.DataSetSource(SimpleDataSetConfigurationRowId, SourceName)
    WHERE IsCurrent = 1 AND SimpleDataSetConfigurationRowId IS NOT NULL AND IsDeleted = 0;
GO
CREATE UNIQUE INDEX UX_DataSetSource_DataSetId_SourceName_Current_Compound
    ON data.DataSetSource(CompoundDataSetConfigurationRowId, SourceName)
    WHERE IsCurrent = 1 AND CompoundDataSetConfigurationRowId IS NOT NULL AND IsDeleted = 0;
GO
CREATE UNIQUE INDEX UX_DataSetSource_DataSetId_SourceName_Current_Federated
    ON data.DataSetSource(FederatedDataSetConfigurationRowId, SourceName)
    WHERE IsCurrent = 1 AND FederatedDataSetConfigurationRowId IS NOT NULL AND IsDeleted = 0;
GO

GO

-- Extended properties. Why they live here rather than in a separate script:
-- ConfigurationDb.ExtendedProperties.sql was excluded from the build (<Build Remove>), so every
-- property it held described the schema without ever reaching it. Beside the table, they deploy.
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Data Set Source configuration', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetSource';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Surrogate primary key (auto-generated sequential GUID)', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetSource', @level2type=N'COLUMN', @level2name=N'RowId';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Business identifier (unique across current versions)', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetSource', @level2type=N'COLUMN', @level2name=N'Id';
GO

GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Foreign key to DataSet (physical row)', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetSource', @level2type=N'COLUMN', @level2name=N'SimpleDataSetConfigurationRowId';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Foreign key to DataSet (physical row)', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetSource', @level2type=N'COLUMN', @level2name=N'CompoundDataSetConfigurationRowId';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Foreign key to DataSet (physical row)', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetSource', @level2type=N'COLUMN', @level2name=N'FederatedDataSetConfigurationRowId';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Source name', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetSource', @level2type=N'COLUMN', @level2name=N'SourceName';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Data Store name', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetSource', @level2type=N'COLUMN', @level2name=N'DataStoreName';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Connection name', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetSource', @level2type=N'COLUMN', @level2name=N'ConnectionName';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Foreign key to Container (logical)', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetSource', @level2type=N'COLUMN', @level2name=N'ContainerId';
GO
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Connection type discriminator', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetSource', @level2type=N'COLUMN', @level2name=N'ConnectionType';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Priority', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetSource', @level2type=N'COLUMN', @level2name=N'Priority';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Supports Predicate Pushdown', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetSource', @level2type=N'COLUMN', @level2name=N'SupportsPredicatePushdown';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Logical container name within the path (e.g., table/view name)', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetSource', @level2type=N'COLUMN', @level2name=N'ContainerName';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'HTTP Endpoint', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetSource', @level2type=N'COLUMN', @level2name=N'HttpEndpoint';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'HTTP Method', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetSource', @level2type=N'COLUMN', @level2name=N'HttpMethod';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'File Path', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetSource', @level2type=N'COLUMN', @level2name=N'FilePath';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'File Format', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetSource', @level2type=N'COLUMN', @level2name=N'FileFormat';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Mapper Type name', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetSource', @level2type=N'COLUMN', @level2name=N'MapperTypeName';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Record Selector', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetSource', @level2type=N'COLUMN', @level2name=N'RecordSelector';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Denormalized name of the source DataSet for UI display (null for DataStore or Calculation sources)', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetSource', @level2type=N'COLUMN', @level2name=N'SourceDataSetName';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Current version indicator (1=active, 0=superseded)', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetSource', @level2type=N'COLUMN', @level2name=N'IsCurrent';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Soft delete flag (1=deleted, 0=active)', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetSource', @level2type=N'COLUMN', @level2name=N'IsDeleted';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Original source system creation timestamp', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetSource', @level2type=N'COLUMN', @level2name=N'SrcCreateDate';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Record creation timestamp', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetSource', @level2type=N'COLUMN', @level2name=N'CreateDate';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Database principal who created the record', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetSource', @level2type=N'COLUMN', @level2name=N'CreateBy';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Application user who initiated the creation', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetSource', @level2type=N'COLUMN', @level2name=N'CreateOnBehalfOf';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Last modification timestamp', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetSource', @level2type=N'COLUMN', @level2name=N'ModifyDate';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Database principal who last modified the record', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetSource', @level2type=N'COLUMN', @level2name=N'ModifyBy';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Application user who initiated the modification', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetSource', @level2type=N'COLUMN', @level2name=N'ModifyOnBehalfOf';
GO
