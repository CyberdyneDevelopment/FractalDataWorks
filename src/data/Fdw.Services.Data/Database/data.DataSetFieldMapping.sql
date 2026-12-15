CREATE TABLE data.DataSetFieldMapping
    (
         RowId                   INT IDENTITY(1,1) NOT NULL
        ,Id                      UNIQUEIDENTIFIER   NOT NULL
        ,DataSetSourceRowId      INT   NOT NULL
        ,LogicalFieldName              VARCHAR(200)      NOT NULL
        ,SourceKind                    VARCHAR(20)       NOT NULL
        ,PhysicalFieldName             VARCHAR(200)      NULL
        ,SourceDataSetId            UNIQUEIDENTIFIER   NULL
        ,SourceDataSetFieldId       UNIQUEIDENTIFIER   NULL
        ,SourceCalculationId        UNIQUEIDENTIFIER   NULL
        ,TransformationTypeName        VARCHAR(100)      NULL
        ,Ordinal                       INT                NOT NULL
        ,TenantId                      UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId       UNIQUEIDENTIFIER   NULL
        ,IsCurrent               BIT                NOT NULL DEFAULT 1
        ,IsDeleted               BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate           DATETIMEOFFSET     NULL
        ,CreateDate              DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf        VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate              DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf        VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_DataSetFieldMapping_DataSetSource FOREIGN KEY (DataSetSourceRowId) REFERENCES data.DataSetSource(RowId)
        ,CONSTRAINT PK_DataSetFieldMapping PRIMARY KEY CLUSTERED (RowId)
        ,CONSTRAINT CK_DataSetFieldMapping_SourceKind CHECK (SourceKind IN ('DataStore', 'DataSet', 'Calculation'))
    );
GO

-- FDW-9487: a configuration write closes or deletes this table's rows by DataSetSourceRowId with a forced seek (WITH (FORCESEEK)); without an index a close can
-- seek on, the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_DataSetFieldMapping_DataSetSourceRowId
    ON data.DataSetFieldMapping(DataSetSourceRowId);
GO


CREATE INDEX IX_DataSetFieldMapping_Id
    ON data.DataSetFieldMapping(Id);
GO

CREATE INDEX IX_DataSetFieldMapping_IsCurrent
    ON data.DataSetFieldMapping(IsCurrent);
GO

CREATE INDEX IX_DataSetFieldMapping_IsDeleted
    ON data.DataSetFieldMapping(IsDeleted);
GO

CREATE UNIQUE INDEX UX_DataSetFieldMapping_Id_Current
    ON data.DataSetFieldMapping(Id)
    WHERE IsCurrent = 1;
GO

CREATE UNIQUE INDEX UX_DataSetFieldMapping_SourceId_LogicalFieldName_Current
    ON data.DataSetFieldMapping(DataSetSourceRowId, LogicalFieldName)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

GO

-- Extended properties. Why they live here rather than in a separate script:
-- ConfigurationDb.ExtendedProperties.sql was excluded from the build (<Build Remove>), so every
-- property it held described the schema without ever reaching it. Beside the table, they deploy.
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Data Set Field Mapping configuration', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetFieldMapping';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Surrogate primary key (auto-generated sequential GUID)', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetFieldMapping', @level2type=N'COLUMN', @level2name=N'RowId';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Business identifier (unique across current versions)', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetFieldMapping', @level2type=N'COLUMN', @level2name=N'Id';
GO
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Foreign key to DataSetSource (physical row)', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetFieldMapping', @level2type=N'COLUMN', @level2name=N'DataSetSourceRowId';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Logical Field name', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetFieldMapping', @level2type=N'COLUMN', @level2name=N'LogicalFieldName';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Physical Field name', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetFieldMapping', @level2type=N'COLUMN', @level2name=N'PhysicalFieldName';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Ordinal', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetFieldMapping', @level2type=N'COLUMN', @level2name=N'Ordinal';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Current version indicator (1=active, 0=superseded)', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetFieldMapping', @level2type=N'COLUMN', @level2name=N'IsCurrent';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Soft delete flag (1=deleted, 0=active)', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetFieldMapping', @level2type=N'COLUMN', @level2name=N'IsDeleted';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Original source system creation timestamp', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetFieldMapping', @level2type=N'COLUMN', @level2name=N'SrcCreateDate';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Record creation timestamp', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetFieldMapping', @level2type=N'COLUMN', @level2name=N'CreateDate';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Database principal who created the record', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetFieldMapping', @level2type=N'COLUMN', @level2name=N'CreateBy';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Application user who initiated the creation', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetFieldMapping', @level2type=N'COLUMN', @level2name=N'CreateOnBehalfOf';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Last modification timestamp', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetFieldMapping', @level2type=N'COLUMN', @level2name=N'ModifyDate';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Database principal who last modified the record', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetFieldMapping', @level2type=N'COLUMN', @level2name=N'ModifyBy';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Application user who initiated the modification', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'DataSetFieldMapping', @level2type=N'COLUMN', @level2name=N'ModifyOnBehalfOf';
GO
