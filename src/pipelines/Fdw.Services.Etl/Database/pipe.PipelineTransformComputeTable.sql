-- FDW-1231 (PipelineTransformComputeTable). One table input of the Built transformation a Compute stage applies and where its rows come from: Stage (the rows arriving at the stage), DataSet (the named data set) or Output (a named output an earlier stage wrote).
CREATE TABLE pipe.PipelineTransformComputeTable
    (
         RowId                                 INT IDENTITY(1,1)     NOT NULL
        ,Id                                    UNIQUEIDENTIFIER      NOT NULL
        ,PipelineTransformRowId                INT                   NOT NULL
        ,TableName                              VARCHAR(256)          NOT NULL
        ,FromKind                               VARCHAR(20)           NOT NULL
        ,FromName                               VARCHAR(256)          NULL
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
        ,CONSTRAINT FK_PipelineTransformComputeTable_PipelineTransform FOREIGN KEY (PipelineTransformRowId) REFERENCES pipe.PipelineTransform(RowId)
        ,CONSTRAINT PK_PipelineTransformComputeTable PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_PipelineTransformComputeTable_Id
    ON pipe.PipelineTransformComputeTable(Id);
GO

CREATE INDEX IX_PipelineTransformComputeTable_IsCurrent
    ON pipe.PipelineTransformComputeTable(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_PipelineTransformComputeTable_IsDeleted
    ON pipe.PipelineTransformComputeTable(IsDeleted);
GO

CREATE INDEX IX_PipelineTransformComputeTable_PipelineTransformRowId
    ON pipe.PipelineTransformComputeTable(PipelineTransformRowId);
GO

CREATE UNIQUE INDEX UX_PipelineTransformComputeTable_Id_Current
    ON pipe.PipelineTransformComputeTable(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_PipelineTransformComputeTable_PipelineTransformRowId_TableName_Current
    ON pipe.PipelineTransformComputeTable(PipelineTransformRowId, TableName)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_PipelineTransformComputeTable_TenantId
    ON pipe.PipelineTransformComputeTable(TenantId);
GO

EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'One table input of the Built transformation a Compute stage applies and where its rows come from: Stage (the rows arriving at the stage), DataSet (the named data set) or Output (a named output an earlier stage wrote).', @level0type=N'SCHEMA', @level0name=N'pipe', @level1type=N'TABLE', @level1name=N'PipelineTransformComputeTable';
GO
