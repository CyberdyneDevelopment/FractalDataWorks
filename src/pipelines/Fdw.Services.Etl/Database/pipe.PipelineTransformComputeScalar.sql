-- FDW-1231 (PipelineTransformComputeScalar). One single value a Compute stage hands to an input of the Built transformation it applies, written as text with its type (Number, Flag or Text).
CREATE TABLE pipe.PipelineTransformComputeScalar
    (
         RowId                                 INT IDENTITY(1,1)     NOT NULL
        ,Id                                    UNIQUEIDENTIFIER      NOT NULL
        ,PipelineTransformRowId                INT                   NOT NULL
        ,InputName                              VARCHAR(256)          NOT NULL
        ,ValueText                              VARCHAR(4000)         NOT NULL
        ,ValueType                              VARCHAR(20)           NOT NULL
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
        ,CONSTRAINT FK_PipelineTransformComputeScalar_PipelineTransform FOREIGN KEY (PipelineTransformRowId) REFERENCES pipe.PipelineTransform(RowId)
        ,CONSTRAINT PK_PipelineTransformComputeScalar PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_PipelineTransformComputeScalar_Id
    ON pipe.PipelineTransformComputeScalar(Id);
GO

CREATE INDEX IX_PipelineTransformComputeScalar_IsCurrent
    ON pipe.PipelineTransformComputeScalar(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_PipelineTransformComputeScalar_IsDeleted
    ON pipe.PipelineTransformComputeScalar(IsDeleted);
GO

CREATE INDEX IX_PipelineTransformComputeScalar_PipelineTransformRowId
    ON pipe.PipelineTransformComputeScalar(PipelineTransformRowId);
GO

CREATE UNIQUE INDEX UX_PipelineTransformComputeScalar_Id_Current
    ON pipe.PipelineTransformComputeScalar(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_PipelineTransformComputeScalar_PipelineTransformRowId_InputName_Current
    ON pipe.PipelineTransformComputeScalar(PipelineTransformRowId, InputName)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_PipelineTransformComputeScalar_TenantId
    ON pipe.PipelineTransformComputeScalar(TenantId);
GO

EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'One single value a Compute stage hands to an input of the Built transformation it applies, written as text with its type (Number, Flag or Text).', @level0type=N'SCHEMA', @level0name=N'pipe', @level1type=N'TABLE', @level1name=N'PipelineTransformComputeScalar';
GO
