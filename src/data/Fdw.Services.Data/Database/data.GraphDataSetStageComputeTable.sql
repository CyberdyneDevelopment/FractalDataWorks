-- A stage of a Graph data set's component (FDW-5287): the shape of pipe.PipelineTransformComputeTable for a component of a stage tool kind; the original's account of the table follows.
-- FDW-1231 (GraphDataSetStageComputeTable). One table input of the Built transformation a Compute stage applies and where its rows come from: Stage (the rows arriving at the stage), DataSet (the named data set) or Output (a named output an earlier stage wrote).
CREATE TABLE data.GraphDataSetStageComputeTable
    (
         RowId                                 INT IDENTITY(1,1)     NOT NULL
        ,Id                                    UNIQUEIDENTIFIER      NOT NULL
        ,GraphDataSetStageRowId                INT                   NOT NULL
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
        ,CONSTRAINT FK_GraphDataSetStageComputeTable_GraphDataSetStage FOREIGN KEY (GraphDataSetStageRowId) REFERENCES data.GraphDataSetStage(RowId)
        ,CONSTRAINT PK_GraphDataSetStageComputeTable PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_GraphDataSetStageComputeTable_Id
    ON data.GraphDataSetStageComputeTable(Id);
GO

CREATE INDEX IX_GraphDataSetStageComputeTable_IsCurrent
    ON data.GraphDataSetStageComputeTable(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_GraphDataSetStageComputeTable_IsDeleted
    ON data.GraphDataSetStageComputeTable(IsDeleted);
GO

CREATE INDEX IX_GraphDataSetStageComputeTable_GraphDataSetStageRowId
    ON data.GraphDataSetStageComputeTable(GraphDataSetStageRowId);
GO

CREATE UNIQUE INDEX UX_GraphDataSetStageComputeTable_Id_Current
    ON data.GraphDataSetStageComputeTable(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_GraphDataSetStageComputeTable_GraphDataSetStageRowId_TableName_Current
    ON data.GraphDataSetStageComputeTable(GraphDataSetStageRowId, TableName)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_GraphDataSetStageComputeTable_TenantId
    ON data.GraphDataSetStageComputeTable(TenantId);
GO

EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'One table input of the Built transformation a Compute stage applies and where its rows come from: Stage (the rows arriving at the stage), DataSet (the named data set) or Output (a named output an earlier stage wrote).', @level0type=N'SCHEMA', @level0name=N'data', @level1type=N'TABLE', @level1name=N'GraphDataSetStageComputeTable';
GO
