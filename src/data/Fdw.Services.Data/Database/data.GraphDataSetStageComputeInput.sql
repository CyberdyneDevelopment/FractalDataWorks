-- A stage of a Graph data set's component (FDW-5287): the shape of pipe.PipelineTransformComputeInput for a component of a stage tool kind; the original's account of the table follows.
-- FDW-1209 (the Compute stage). One row per input of the Built transformation a Compute stage applies: which field of the
-- stage's record feeds that input. A cascade child of data.GraphDataSetStage. The Built transformation declares its inputs by name
-- (transform.BuiltTransformationConfigurationInput); this table says, for this stage, where each one comes from.
-- Why no DEFAULT on InputName or SourceField: whoever states the stage states both; an input with no row fails the run.
CREATE TABLE data.GraphDataSetStageComputeInput
    (
         RowId                                 INT IDENTITY(1,1)     NOT NULL
        ,Id                                    UNIQUEIDENTIFIER      NOT NULL
        ,GraphDataSetStageRowId                INT                   NOT NULL
        ,InputName                             VARCHAR(256)          NOT NULL
        ,SourceField                           VARCHAR(256)          NOT NULL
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
        ,CONSTRAINT FK_GraphDataSetStageComputeInput_GraphDataSetStage FOREIGN KEY (GraphDataSetStageRowId) REFERENCES data.GraphDataSetStage(RowId)
        ,CONSTRAINT PK_GraphDataSetStageComputeInput PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_GraphDataSetStageComputeInput_Id
    ON data.GraphDataSetStageComputeInput(Id);
GO

CREATE INDEX IX_GraphDataSetStageComputeInput_IsCurrent
    ON data.GraphDataSetStageComputeInput(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_GraphDataSetStageComputeInput_IsDeleted
    ON data.GraphDataSetStageComputeInput(IsDeleted);
GO

CREATE INDEX IX_GraphDataSetStageComputeInput_GraphDataSetStageRowId
    ON data.GraphDataSetStageComputeInput(GraphDataSetStageRowId);
GO

CREATE UNIQUE INDEX UX_GraphDataSetStageComputeInput_Id_Current
    ON data.GraphDataSetStageComputeInput(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_GraphDataSetStageComputeInput_GraphDataSetStageRowId_InputName_Current
    ON data.GraphDataSetStageComputeInput(GraphDataSetStageRowId, InputName)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_GraphDataSetStageComputeInput_TenantId
    ON data.GraphDataSetStageComputeInput(TenantId);
GO

EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'One input of the Built transformation a Compute stage applies: which field of the stage record feeds the input named InputName (FDW-1209)', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'GraphDataSetStageComputeInput';
GO
