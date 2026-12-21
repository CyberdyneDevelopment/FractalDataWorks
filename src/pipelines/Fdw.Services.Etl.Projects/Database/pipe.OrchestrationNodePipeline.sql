CREATE TABLE pipe.OrchestrationNodePipeline
(
     RowId                    INT IDENTITY(1,1) NOT NULL
    ,Id                       UNIQUEIDENTIFIER   NOT NULL
    ,OrchestrationNodeConfigurationId                   UNIQUEIDENTIFIER   NOT NULL
    ,OrchestrationNodeConfigurationRowId                INT   NOT NULL
    ,PipelineId               UNIQUEIDENTIFIER   NOT NULL
    ,Ordinal                  INT                NOT NULL DEFAULT 0
    ,IsCurrent                BIT                NOT NULL DEFAULT 1
    ,IsDeleted                BIT                NOT NULL DEFAULT 0
    ,SrcCreateDate            DATETIMEOFFSET     NULL
    ,CreateDate               DATETIMEOFFSET     NOT NULL DEFAULT (sysutcdatetime())
    ,CreateBy                 UNIQUEIDENTIFIER   NULL
    ,CreateOnBehalfOf         UNIQUEIDENTIFIER   NULL
    ,ModifyDate               DATETIMEOFFSET     NOT NULL DEFAULT (sysutcdatetime())
    ,ModifyBy                 UNIQUEIDENTIFIER   NULL
    ,ModifyOnBehalfOf         UNIQUEIDENTIFIER   NULL
    ,CONSTRAINT FK_OrchestrationNodePipeline_OrchestrationNodeConfiguration FOREIGN KEY (OrchestrationNodeConfigurationRowId) REFERENCES pipe.OrchestrationNodeConfiguration(RowId)
    ,CONSTRAINT FK_OrchestrationNodePipeline_Pipeline FOREIGN KEY (PipelineId) REFERENCES pipe.Pipeline(Id)
    ,CONSTRAINT PK_OrchestrationNodePipeline PRIMARY KEY CLUSTERED (RowId)
);
GO

CREATE INDEX IX_OrchestrationNodePipeline_Id
    ON pipe.OrchestrationNodePipeline(Id);
GO

CREATE INDEX IX_OrchestrationNodePipeline_IsCurrent
    ON pipe.OrchestrationNodePipeline(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_OrchestrationNodePipeline_IsDeleted
    ON pipe.OrchestrationNodePipeline(IsDeleted);
GO

CREATE UNIQUE INDEX UX_OrchestrationNodePipeline_Id_Current
    ON pipe.OrchestrationNodePipeline(Id)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_OrchestrationNodePipeline_NodeRowId_Ordinal
    ON pipe.OrchestrationNodePipeline(OrchestrationNodeConfigurationRowId, Ordinal)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_OrchestrationNodePipeline_Node_Pipeline_Current
    ON pipe.OrchestrationNodePipeline(OrchestrationNodeConfigurationRowId, PipelineId)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by OrchestrationNodeConfigurationRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_OrchestrationNodePipeline_OrchestrationNodeConfigurationRowId
    ON pipe.OrchestrationNodePipeline(OrchestrationNodeConfigurationRowId);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by PipelineId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_OrchestrationNodePipeline_PipelineId
    ON pipe.OrchestrationNodePipeline(PipelineId);
GO
