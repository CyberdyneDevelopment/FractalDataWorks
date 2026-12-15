-- A stage of a Graph data set's component (FDW-5287): the shape of pipe.PipelineTransformGroupByField for a component of a stage tool kind; the original's account of the table follows.
-- Why: FDW-556 — Aggregate transforms need a group-by column list; none existed previously (the JSON
-- blob mechanism this replaces carried GroupByFields inline). One row per group-by field, ordered by
-- Ordinal.
CREATE TABLE data.GraphDataSetStageGroupByField
    (
         RowId                    INT IDENTITY(1,1) NOT NULL
        ,Id                       UNIQUEIDENTIFIER   NOT NULL
        ,GraphDataSetStageRowId   INT   NOT NULL
        ,[Name]                   VARCHAR(256)       NOT NULL
        ,FieldName                VARCHAR(256)       NOT NULL
        ,Ordinal                  INT                NOT NULL DEFAULT 0
        ,TenantId              UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId    UNIQUEIDENTIFIER   NULL
        ,IsCurrent                BIT                NOT NULL DEFAULT 1
        ,IsDeleted                BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate            DATETIMEOFFSET     NULL
        ,CreateDate               DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                 VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf         VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate               DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                 VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf         VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_GraphDataSetStageGroupByField_GraphDataSetStage FOREIGN KEY (GraphDataSetStageRowId) REFERENCES data.GraphDataSetStage(RowId)
        ,CONSTRAINT PK_GraphDataSetStageGroupByField PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_GraphDataSetStageGroupByField_Id
    ON data.GraphDataSetStageGroupByField(Id);
GO

CREATE INDEX IX_GraphDataSetStageGroupByField_IsCurrent
    ON data.GraphDataSetStageGroupByField(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_GraphDataSetStageGroupByField_IsDeleted
    ON data.GraphDataSetStageGroupByField(IsDeleted);
GO

CREATE INDEX IX_GraphDataSetStageGroupByField_GraphDataSetStageRowId
    ON data.GraphDataSetStageGroupByField(GraphDataSetStageRowId);
GO

CREATE UNIQUE INDEX UX_GraphDataSetStageGroupByField_Id_Current
    ON data.GraphDataSetStageGroupByField(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_GraphDataSetStageGroupByField_TenantId
    ON data.GraphDataSetStageGroupByField(TenantId);
GO
