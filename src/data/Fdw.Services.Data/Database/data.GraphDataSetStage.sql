-- A stage of a Graph data set's component (FDW-5287): the shape of pipe.PipelineTransform for a component of a stage tool kind; the original's account of the table follows.
-- GraphDataSetStage is the umbrella row for any operation in a pipeline (transform, aggregation,
-- windowed, or configured-calculation). The OperationType column maps to OperationTypes.ByName().
-- Sub-type configuration lives in the data.GraphDataSetStage* tables.
-- Why this name: FDW-389 renamed these tables to *Operation*, the C# types never followed, and
-- FDW-556 renamed the child FK columns back to GraphDataSetStage* to match the generator-derived
-- cascade FK. The table names are the last piece; they now agree with both.
CREATE TABLE data.GraphDataSetStage
    (
         RowId              INT IDENTITY(1,1) NOT NULL
        ,Id                 UNIQUEIDENTIFIER   NOT NULL
        -- Why a component key: a stage is the settings of a graph tool and belongs to its component alone (FDW-1396; kind Stage, one stage each).
        ,GraphDataSetComponentRowId                INT   NULL
        ,[Name]             VARCHAR(256)       NOT NULL
        ,OperationType      VARCHAR(100)       NOT NULL
        ,ExecutionOrder     INT                NOT NULL
        ,IsEnabled          BIT                NOT NULL
        ,FilterExpression   VARCHAR(2000)      NULL
        -- Why NULL with no default (FDW-1109): OrderField and KeepRule belong to a LatestBy transform only, and a LatestBy states both;
        -- the engine refuses a LatestBy that does not, it never picks a column or a rule. KeepRule is a KeepRules option name (First or Last).
        ,OrderField         VARCHAR(256)       NULL
        ,KeepRule           VARCHAR(10)        NULL
        -- Why NULL with no default (FDW-1120): OnFail belongs to a Validate transform only, and a Validate states it; the engine
        -- refuses a Validate that does not, it never picks an action. OnFail is a ValidateFailActions option name (Reject or Fail).
        ,OnFail             VARCHAR(10)        NULL
        -- Why NULL with no default (FDW-1209): ComputeTransformationId belongs to a Compute transform only, and a Compute states it;
        -- the engine refuses a Compute that does not, it never picks a transformation. It is the Id of the Built transformation
        -- (transform.Transformation) the stage applies to each record; the stage's inputs are rows of data.GraphDataSetStageComputeInput.
        ,ComputeTransformationId UNIQUEIDENTIFIER NULL
        -- Why NULL with no default (FDW-1246): ComputeOnRowFailure belongs to a Compute transform that reads and writes tables, and that
        -- Compute states it; the engine refuses one that does not, it never picks what a failing row does. It is a RowFailureActions
        -- option name: Fail, Skip or Reject.
        ,ComputeOnRowFailure     VARCHAR(16)        NULL
        ,TenantId             UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId    UNIQUEIDENTIFIER   NULL
        ,IsCurrent          BIT                NOT NULL DEFAULT 1
        ,IsDeleted          BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate      DATETIMEOFFSET     NULL
        ,CreateDate         DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy           VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf   VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate         DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy           VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf   VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_GraphDataSetStage_GraphDataSetComponent FOREIGN KEY (GraphDataSetComponentRowId) REFERENCES data.GraphDataSetComponent(RowId)
        ,CONSTRAINT FK_GraphDataSetStage_ComputeTransformation FOREIGN KEY (ComputeTransformationId) REFERENCES transform.Transformation(Id)
        ,CONSTRAINT CK_GraphDataSetStage_OwnedByComponent CHECK (GraphDataSetComponentRowId IS NOT NULL)
        ,CONSTRAINT PK_GraphDataSetStage PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by ComputeTransformationId under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_GraphDataSetStage_ComputeTransformationId
    ON data.GraphDataSetStage(ComputeTransformationId);
GO

CREATE INDEX IX_GraphDataSetStage_Id
    ON data.GraphDataSetStage(Id);
GO

CREATE INDEX IX_GraphDataSetStage_IsCurrent
    ON data.GraphDataSetStage(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_GraphDataSetStage_IsDeleted
    ON data.GraphDataSetStage(IsDeleted);
GO

CREATE INDEX IX_GraphDataSetStage_GraphDataSetComponentRowId
    ON data.GraphDataSetStage(GraphDataSetComponentRowId);
GO

CREATE INDEX IX_GraphDataSetStage_OperationType
    ON data.GraphDataSetStage(OperationType);
GO

CREATE UNIQUE INDEX UX_GraphDataSetStage_Id_Current
    ON data.GraphDataSetStage(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_GraphDataSetStage_TenantId
    ON data.GraphDataSetStage(TenantId);
GO

GO

-- Extended properties. Why they live here rather than in a separate script:
-- ConfigurationDb.ExtendedProperties.sql was excluded from the build (<Build Remove>), so every
-- property it held described the schema without ever reaching it. Beside the table, they deploy.
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Graph data set stage configuration', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'GraphDataSetStage';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Business identifier (unique across current versions)', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'GraphDataSetStage', @level2type=N'COLUMN', @level2name=N'Id';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Unique name identifier', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'GraphDataSetStage', @level2type=N'COLUMN', @level2name=N'Name';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Operation type discriminator', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'GraphDataSetStage', @level2type=N'COLUMN', @level2name=N'OperationType';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Execution Order', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'GraphDataSetStage', @level2type=N'COLUMN', @level2name=N'ExecutionOrder';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Whether this item is enabled', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'GraphDataSetStage', @level2type=N'COLUMN', @level2name=N'IsEnabled';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Filter Expression', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'GraphDataSetStage', @level2type=N'COLUMN', @level2name=N'FilterExpression';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Order column of a LatestBy transform (the field whose largest or smallest value wins)', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'GraphDataSetStage', @level2type=N'COLUMN', @level2name=N'OrderField';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Keep rule of a LatestBy transform: First keeps the row with the smallest order value, Last the largest', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'GraphDataSetStage', @level2type=N'COLUMN', @level2name=N'KeepRule';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'What a Validate transform does with a record that fails a check: Reject drops it and reports the check, Fail stops the run', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'GraphDataSetStage', @level2type=N'COLUMN', @level2name=N'OnFail';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'The Built transformation a Compute transform applies to each record, by the Id of its transform.Transformation row (FDW-1209)', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'GraphDataSetStage', @level2type=N'COLUMN', @level2name=N'ComputeTransformationId';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'What a Compute transform that reads and writes tables does when one row fails: Fail, Skip or Reject (FDW-1246)', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'GraphDataSetStage', @level2type=N'COLUMN', @level2name=N'ComputeOnRowFailure';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Current version indicator (1=active, 0=superseded)', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'GraphDataSetStage', @level2type=N'COLUMN', @level2name=N'IsCurrent';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Soft delete flag (1=deleted, 0=active)', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'GraphDataSetStage', @level2type=N'COLUMN', @level2name=N'IsDeleted';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Original source system creation timestamp', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'GraphDataSetStage', @level2type=N'COLUMN', @level2name=N'SrcCreateDate';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Record creation timestamp', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'GraphDataSetStage', @level2type=N'COLUMN', @level2name=N'CreateDate';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Database principal who created the record', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'GraphDataSetStage', @level2type=N'COLUMN', @level2name=N'CreateBy';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Application user who initiated the creation', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'GraphDataSetStage', @level2type=N'COLUMN', @level2name=N'CreateOnBehalfOf';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Last modification timestamp', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'GraphDataSetStage', @level2type=N'COLUMN', @level2name=N'ModifyDate';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Database principal who last modified the record', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'GraphDataSetStage', @level2type=N'COLUMN', @level2name=N'ModifyBy';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Application user who initiated the modification', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'GraphDataSetStage', @level2type=N'COLUMN', @level2name=N'ModifyOnBehalfOf';
GO
