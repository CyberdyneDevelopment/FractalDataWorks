-- A stage of a Graph data set's component (FDW-5287): the shape of pipe.PipelineTransformComputeOutput for a component of a stage tool kind; the original's account of the table follows.
-- FDW-1231 (GraphDataSetStageComputeOutput). Where one table output of the Built transformation a Compute stage applies goes: Replace (the rows become the stage's rows) or Named (kept under RouteName for later stages).
CREATE TABLE data.GraphDataSetStageComputeOutput
    (
         RowId                                 INT IDENTITY(1,1)     NOT NULL
        ,Id                                    UNIQUEIDENTIFIER      NOT NULL
        ,GraphDataSetStageRowId                INT                   NOT NULL
        ,OutputName                             VARCHAR(256)          NOT NULL
        ,Route                                  VARCHAR(20)           NOT NULL
        ,RouteName                              VARCHAR(256)          NULL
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
        ,CONSTRAINT FK_GraphDataSetStageComputeOutput_GraphDataSetStage FOREIGN KEY (GraphDataSetStageRowId) REFERENCES data.GraphDataSetStage(RowId)
        ,CONSTRAINT PK_GraphDataSetStageComputeOutput PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_GraphDataSetStageComputeOutput_Id
    ON data.GraphDataSetStageComputeOutput(Id);
GO

CREATE INDEX IX_GraphDataSetStageComputeOutput_IsCurrent
    ON data.GraphDataSetStageComputeOutput(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_GraphDataSetStageComputeOutput_IsDeleted
    ON data.GraphDataSetStageComputeOutput(IsDeleted);
GO

CREATE INDEX IX_GraphDataSetStageComputeOutput_GraphDataSetStageRowId
    ON data.GraphDataSetStageComputeOutput(GraphDataSetStageRowId);
GO

CREATE UNIQUE INDEX UX_GraphDataSetStageComputeOutput_Id_Current
    ON data.GraphDataSetStageComputeOutput(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_GraphDataSetStageComputeOutput_GraphDataSetStageRowId_OutputName_Current
    ON data.GraphDataSetStageComputeOutput(GraphDataSetStageRowId, OutputName)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_GraphDataSetStageComputeOutput_TenantId
    ON data.GraphDataSetStageComputeOutput(TenantId);
GO

EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Where one table output of the Built transformation a Compute stage applies goes: Replace (the rows become the stage''s rows) or Named (kept under RouteName for later stages).', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'GraphDataSetStageComputeOutput';
GO
