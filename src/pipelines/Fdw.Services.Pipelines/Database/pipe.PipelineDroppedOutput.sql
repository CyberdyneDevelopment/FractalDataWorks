-- FDW-1396. An output node that is deliberately not linked: its rows are discarded, stated rather than assumed. A graph is refused when an output is neither linked nor dropped.
CREATE TABLE pipe.PipelineDroppedOutput
    (
         RowId                                 INT IDENTITY(1,1)     NOT NULL
        ,Id                                    UNIQUEIDENTIFIER      NOT NULL
        ,GraphPipelineConfigurationRowId       INT                   NOT NULL
        ,ComponentName                          VARCHAR(256)           NOT NULL
        ,OutputName                             VARCHAR(200)           NOT NULL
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
        ,CONSTRAINT FK_PipelineDroppedOutput_GraphPipelineConfiguration FOREIGN KEY (GraphPipelineConfigurationRowId) REFERENCES pipe.GraphPipelineConfiguration(RowId)
        ,CONSTRAINT PK_PipelineDroppedOutput PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_PipelineDroppedOutput_Id
    ON pipe.PipelineDroppedOutput(Id);
GO

CREATE INDEX IX_PipelineDroppedOutput_IsCurrent
    ON pipe.PipelineDroppedOutput(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_PipelineDroppedOutput_IsDeleted
    ON pipe.PipelineDroppedOutput(IsDeleted);
GO

CREATE INDEX IX_PipelineDroppedOutput_GraphPipelineConfigurationRowId
    ON pipe.PipelineDroppedOutput(GraphPipelineConfigurationRowId);
GO

CREATE UNIQUE INDEX UX_PipelineDroppedOutput_Id_Current
    ON pipe.PipelineDroppedOutput(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_PipelineDroppedOutput_GraphPipelineConfigurationRowId_ComponentName_OutputName_Current
    ON pipe.PipelineDroppedOutput(GraphPipelineConfigurationRowId, ComponentName, OutputName)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_PipelineDroppedOutput_TenantId
    ON pipe.PipelineDroppedOutput(TenantId);
GO

EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'An output node of a graph that is deliberately not linked: its rows are discarded (FDW-1396).', @level0type=N'SCHEMA', @level0name=N'pipe', @level1type=N'TABLE', @level1name=N'PipelineDroppedOutput';
GO
