-- Sub-type configuration table for Aggregation-type operations, named to match its own
-- PipelineTransform* FK columns and the PipelineTransformConfiguration C# type (FDW-717).
-- FK renamed to PipelineTransformRowId/PipelineTransformRowId (FDW-556) to match the generator-derived
-- cascade FK for PipelineTransformConfiguration.
CREATE TABLE pipe.PipelineTransformAggregation
    (
         RowId                      INT IDENTITY(1,1) NOT NULL
        ,Id                         UNIQUEIDENTIFIER   NOT NULL
        ,PipelineTransformRowId     INT   NOT NULL
        ,[Name]                     VARCHAR(256)       NOT NULL
        ,SourceField                VARCHAR(256)       NOT NULL
        ,AggregateFunction          VARCHAR(100)       NOT NULL
        ,OutputField                VARCHAR(256)       NOT NULL
        ,ExecutionOrder             INT                NOT NULL DEFAULT 0
        ,TenantId              UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId    UNIQUEIDENTIFIER   NULL
        ,IsCurrent                  BIT                NOT NULL DEFAULT 1
        ,IsDeleted                  BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate              DATETIMEOFFSET     NULL
        ,CreateDate                 DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                   VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf           VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate                 DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                   VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf           VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_PipelineTransformAggregation_PipelineTransform FOREIGN KEY (PipelineTransformRowId) REFERENCES pipe.PipelineTransform(RowId)
        ,CONSTRAINT PK_PipelineTransformAggregation PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_PipelineTransformAggregation_Id
    ON pipe.PipelineTransformAggregation(Id);
GO

CREATE INDEX IX_PipelineTransformAggregation_IsCurrent
    ON pipe.PipelineTransformAggregation(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_PipelineTransformAggregation_IsDeleted
    ON pipe.PipelineTransformAggregation(IsDeleted);
GO

CREATE INDEX IX_PipelineTransformAggregation_PipelineTransformRowId
    ON pipe.PipelineTransformAggregation(PipelineTransformRowId);
GO

CREATE UNIQUE INDEX UX_PipelineTransformAggregation_Id_Current
    ON pipe.PipelineTransformAggregation(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_PipelineTransformAggregation_TenantId
    ON pipe.PipelineTransformAggregation(TenantId);
GO

GO

-- Extended properties. Why they live here rather than in a separate script:
-- ConfigurationDb.ExtendedProperties.sql was excluded from the build (<Build Remove>), so every
-- property it held described the schema without ever reaching it. Beside the table, they deploy.
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Pipeline Transform Aggregation configuration', @level0type=N'SCHEMA', @level0name=N'pipe', @level1type=N'TABLE', @level1name=N'PipelineTransformAggregation';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Business identifier (unique across current versions)', @level0type=N'SCHEMA', @level0name=N'pipe', @level1type=N'TABLE', @level1name=N'PipelineTransformAggregation', @level2type=N'COLUMN', @level2name=N'Id';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Unique name identifier', @level0type=N'SCHEMA', @level0name=N'pipe', @level1type=N'TABLE', @level1name=N'PipelineTransformAggregation', @level2type=N'COLUMN', @level2name=N'Name';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Source Field', @level0type=N'SCHEMA', @level0name=N'pipe', @level1type=N'TABLE', @level1name=N'PipelineTransformAggregation', @level2type=N'COLUMN', @level2name=N'SourceField';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Aggregate Function', @level0type=N'SCHEMA', @level0name=N'pipe', @level1type=N'TABLE', @level1name=N'PipelineTransformAggregation', @level2type=N'COLUMN', @level2name=N'AggregateFunction';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Output Field', @level0type=N'SCHEMA', @level0name=N'pipe', @level1type=N'TABLE', @level1name=N'PipelineTransformAggregation', @level2type=N'COLUMN', @level2name=N'OutputField';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Current version indicator (1=active, 0=superseded)', @level0type=N'SCHEMA', @level0name=N'pipe', @level1type=N'TABLE', @level1name=N'PipelineTransformAggregation', @level2type=N'COLUMN', @level2name=N'IsCurrent';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Soft delete flag (1=deleted, 0=active)', @level0type=N'SCHEMA', @level0name=N'pipe', @level1type=N'TABLE', @level1name=N'PipelineTransformAggregation', @level2type=N'COLUMN', @level2name=N'IsDeleted';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Original source system creation timestamp', @level0type=N'SCHEMA', @level0name=N'pipe', @level1type=N'TABLE', @level1name=N'PipelineTransformAggregation', @level2type=N'COLUMN', @level2name=N'SrcCreateDate';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Record creation timestamp', @level0type=N'SCHEMA', @level0name=N'pipe', @level1type=N'TABLE', @level1name=N'PipelineTransformAggregation', @level2type=N'COLUMN', @level2name=N'CreateDate';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Database principal who created the record', @level0type=N'SCHEMA', @level0name=N'pipe', @level1type=N'TABLE', @level1name=N'PipelineTransformAggregation', @level2type=N'COLUMN', @level2name=N'CreateBy';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Application user who initiated the creation', @level0type=N'SCHEMA', @level0name=N'pipe', @level1type=N'TABLE', @level1name=N'PipelineTransformAggregation', @level2type=N'COLUMN', @level2name=N'CreateOnBehalfOf';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Last modification timestamp', @level0type=N'SCHEMA', @level0name=N'pipe', @level1type=N'TABLE', @level1name=N'PipelineTransformAggregation', @level2type=N'COLUMN', @level2name=N'ModifyDate';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Database principal who last modified the record', @level0type=N'SCHEMA', @level0name=N'pipe', @level1type=N'TABLE', @level1name=N'PipelineTransformAggregation', @level2type=N'COLUMN', @level2name=N'ModifyBy';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Application user who initiated the modification', @level0type=N'SCHEMA', @level0name=N'pipe', @level1type=N'TABLE', @level1name=N'PipelineTransformAggregation', @level2type=N'COLUMN', @level2name=N'ModifyOnBehalfOf';
GO
