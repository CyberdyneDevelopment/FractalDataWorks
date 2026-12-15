-- FDW-1231 (PipelineTransformComputeOutput). Where one table output of the Built transformation a Compute stage applies goes: Replace (the rows become the stage's rows) or Named (kept under RouteName for later stages).
CREATE TABLE pipe.PipelineTransformComputeOutput
    (
         RowId                                 INT IDENTITY(1,1)     NOT NULL
        ,Id                                    UNIQUEIDENTIFIER      NOT NULL
        ,PipelineTransformRowId                INT                   NOT NULL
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
        ,CONSTRAINT FK_PipelineTransformComputeOutput_PipelineTransform FOREIGN KEY (PipelineTransformRowId) REFERENCES pipe.PipelineTransform(RowId)
        ,CONSTRAINT PK_PipelineTransformComputeOutput PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_PipelineTransformComputeOutput_Id
    ON pipe.PipelineTransformComputeOutput(Id);
GO

CREATE INDEX IX_PipelineTransformComputeOutput_IsCurrent
    ON pipe.PipelineTransformComputeOutput(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_PipelineTransformComputeOutput_IsDeleted
    ON pipe.PipelineTransformComputeOutput(IsDeleted);
GO

CREATE INDEX IX_PipelineTransformComputeOutput_PipelineTransformRowId
    ON pipe.PipelineTransformComputeOutput(PipelineTransformRowId);
GO

CREATE UNIQUE INDEX UX_PipelineTransformComputeOutput_Id_Current
    ON pipe.PipelineTransformComputeOutput(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_PipelineTransformComputeOutput_PipelineTransformRowId_OutputName_Current
    ON pipe.PipelineTransformComputeOutput(PipelineTransformRowId, OutputName)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_PipelineTransformComputeOutput_TenantId
    ON pipe.PipelineTransformComputeOutput(TenantId);
GO

EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Where one table output of the Built transformation a Compute stage applies goes: Replace (the rows become the stage''s rows) or Named (kept under RouteName for later stages).', @level0type=N'SCHEMA', @level0name=N'pipe', @level1type=N'TABLE', @level1name=N'PipelineTransformComputeOutput';
GO
