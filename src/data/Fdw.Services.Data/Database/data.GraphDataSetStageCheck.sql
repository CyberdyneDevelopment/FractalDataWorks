-- A stage of a Graph data set's component (FDW-5287): the shape of pipe.PipelineTransformCheck for a component of a stage tool kind; the original's account of the table follows.
-- FDW-1120 (pipeline loads item 11, phase 1: the Validate stage). One row per check of a Validate transform, ordered by
-- Ordinal (counted from 1): a record is asked the checks in that order and stops at the first it fails. Expression is a
-- condition in the pipeline's condition language (Fdw.Services.Etl.Predicates.RecordPredicates), and may reference
-- {{run parameters}}. A cascade child of data.GraphDataSetStage, like data.GraphDataSetStageSortField. What a failing
-- record causes (Reject or Fail) is one value for the whole stage and lives on data.GraphDataSetStage (OnFail).
-- Why no DEFAULT on Expression: a check states its condition, nothing guesses one. A blank name, a repeated name within a
-- stage and an unreadable expression are refused when the pipeline is saved.
CREATE TABLE data.GraphDataSetStageCheck
    (
         RowId                                 INT IDENTITY(1,1)     NOT NULL
        ,Id                                    UNIQUEIDENTIFIER      NOT NULL
        ,GraphDataSetStageRowId                INT                   NOT NULL
        ,[Name]                                VARCHAR(256)          NOT NULL
        ,Expression                            VARCHAR(2000)         NOT NULL
        ,Ordinal                               INT                   NOT NULL
        ,TenantId                              UNIQUEIDENTIFIER      NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId                     UNIQUEIDENTIFIER      NULL
        ,IsCurrent                             BIT                   NOT NULL DEFAULT 1
        ,IsDeleted                             BIT                   NOT NULL DEFAULT 0
        ,SrcCreateDate                         DATETIMEOFFSET        NULL
        ,CreateDate                            DATETIMEOFFSET        NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                              VARCHAR(128)          NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf                      VARCHAR(128)          NOT NULL DEFAULT (suser_sname())
        ,ModifyDate                            DATETIMEOFFSET        NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                              VARCHAR(128)          NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf                      VARCHAR(128)          NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_GraphDataSetStageCheck_GraphDataSetStage FOREIGN KEY (GraphDataSetStageRowId) REFERENCES data.GraphDataSetStage(RowId)
        ,CONSTRAINT PK_GraphDataSetStageCheck PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_GraphDataSetStageCheck_Id
    ON data.GraphDataSetStageCheck(Id);
GO

CREATE INDEX IX_GraphDataSetStageCheck_IsCurrent
    ON data.GraphDataSetStageCheck(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_GraphDataSetStageCheck_IsDeleted
    ON data.GraphDataSetStageCheck(IsDeleted);
GO

CREATE INDEX IX_GraphDataSetStageCheck_GraphDataSetStageRowId
    ON data.GraphDataSetStageCheck(GraphDataSetStageRowId);
GO

CREATE UNIQUE INDEX UX_GraphDataSetStageCheck_Id_Current
    ON data.GraphDataSetStageCheck(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_GraphDataSetStageCheck_TenantId
    ON data.GraphDataSetStageCheck(TenantId);
GO

EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Graph data set stage check: a named condition of a Validate transform, asked of every record in ordinal order', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'GraphDataSetStageCheck';
GO
