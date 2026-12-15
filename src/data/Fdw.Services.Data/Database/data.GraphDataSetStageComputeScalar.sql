-- A stage of a Graph data set's component (FDW-5287): the shape of pipe.PipelineTransformComputeScalar for a component of a stage tool kind; the original's account of the table follows.
-- FDW-1231 (GraphDataSetStageComputeScalar). One single value a Compute stage hands to an input of the Built transformation it applies, written as text with its type (Number, Flag or Text).
CREATE TABLE data.GraphDataSetStageComputeScalar
    (
         RowId                                 INT IDENTITY(1,1)     NOT NULL
        ,Id                                    UNIQUEIDENTIFIER      NOT NULL
        ,GraphDataSetStageRowId                INT                   NOT NULL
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
        ,CONSTRAINT FK_GraphDataSetStageComputeScalar_GraphDataSetStage FOREIGN KEY (GraphDataSetStageRowId) REFERENCES data.GraphDataSetStage(RowId)
        ,CONSTRAINT PK_GraphDataSetStageComputeScalar PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_GraphDataSetStageComputeScalar_Id
    ON data.GraphDataSetStageComputeScalar(Id);
GO

CREATE INDEX IX_GraphDataSetStageComputeScalar_IsCurrent
    ON data.GraphDataSetStageComputeScalar(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_GraphDataSetStageComputeScalar_IsDeleted
    ON data.GraphDataSetStageComputeScalar(IsDeleted);
GO

CREATE INDEX IX_GraphDataSetStageComputeScalar_GraphDataSetStageRowId
    ON data.GraphDataSetStageComputeScalar(GraphDataSetStageRowId);
GO

CREATE UNIQUE INDEX UX_GraphDataSetStageComputeScalar_Id_Current
    ON data.GraphDataSetStageComputeScalar(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_GraphDataSetStageComputeScalar_GraphDataSetStageRowId_InputName_Current
    ON data.GraphDataSetStageComputeScalar(GraphDataSetStageRowId, InputName)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_GraphDataSetStageComputeScalar_TenantId
    ON data.GraphDataSetStageComputeScalar(TenantId);
GO

EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'One single value a Compute stage hands to an input of the Built transformation it applies, written as text with its type (Number, Flag or Text).', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'GraphDataSetStageComputeScalar';
GO
