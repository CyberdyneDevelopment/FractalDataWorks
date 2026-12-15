-- FDW-1209 (the Compute stage). One row per input of the Built transformation a Compute stage applies: which field of the
-- stage's record feeds that input. A cascade child of pipe.PipelineTransform. The Built transformation declares its inputs by name
-- (transform.BuiltTransformationConfigurationInput); this table says, for this stage, where each one comes from.
-- Why no DEFAULT on InputName or SourceField: whoever states the stage states both; an input with no row fails the run.
CREATE TABLE pipe.PipelineTransformComputeInput
    (
         RowId                                 INT IDENTITY(1,1)     NOT NULL
        ,Id                                    UNIQUEIDENTIFIER      NOT NULL
        ,PipelineTransformRowId                INT                   NOT NULL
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
        ,CONSTRAINT FK_PipelineTransformComputeInput_PipelineTransform FOREIGN KEY (PipelineTransformRowId) REFERENCES pipe.PipelineTransform(RowId)
        ,CONSTRAINT PK_PipelineTransformComputeInput PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_PipelineTransformComputeInput_Id
    ON pipe.PipelineTransformComputeInput(Id);
GO

CREATE INDEX IX_PipelineTransformComputeInput_IsCurrent
    ON pipe.PipelineTransformComputeInput(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_PipelineTransformComputeInput_IsDeleted
    ON pipe.PipelineTransformComputeInput(IsDeleted);
GO

CREATE INDEX IX_PipelineTransformComputeInput_PipelineTransformRowId
    ON pipe.PipelineTransformComputeInput(PipelineTransformRowId);
GO

CREATE UNIQUE INDEX UX_PipelineTransformComputeInput_Id_Current
    ON pipe.PipelineTransformComputeInput(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_PipelineTransformComputeInput_PipelineTransformRowId_InputName_Current
    ON pipe.PipelineTransformComputeInput(PipelineTransformRowId, InputName)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_PipelineTransformComputeInput_TenantId
    ON pipe.PipelineTransformComputeInput(TenantId);
GO

EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'One input of the Built transformation a Compute stage applies: which field of the stage record feeds the input named InputName (FDW-1209)', @level0type=N'SCHEMA', @level0name=N'pipe', @level1type=N'TABLE', @level1name=N'PipelineTransformComputeInput';
GO
