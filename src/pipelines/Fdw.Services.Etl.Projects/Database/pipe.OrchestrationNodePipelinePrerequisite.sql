CREATE TABLE pipe.OrchestrationNodePipelinePrerequisite
(
     RowId                        INT IDENTITY(1,1) NOT NULL
    ,Id                           UNIQUEIDENTIFIER   NOT NULL
    ,OrchestrationNodeConfigurationRowId                    INT   NOT NULL
    ,PipelineId                   UNIQUEIDENTIFIER   NOT NULL
    ,PrerequisitePipelineId       UNIQUEIDENTIFIER   NOT NULL
    ,IsCurrent                    BIT                NOT NULL DEFAULT 1
    ,IsDeleted                    BIT                NOT NULL DEFAULT 0
    ,SrcCreateDate                DATETIMEOFFSET     NULL
    ,CreateDate                   DATETIMEOFFSET     NOT NULL DEFAULT (sysutcdatetime())
    ,CreateBy                     UNIQUEIDENTIFIER   NULL
    ,CreateOnBehalfOf             UNIQUEIDENTIFIER   NULL
    ,ModifyDate                   DATETIMEOFFSET     NOT NULL DEFAULT (sysutcdatetime())
    ,ModifyBy                     UNIQUEIDENTIFIER   NULL
    ,ModifyOnBehalfOf             UNIQUEIDENTIFIER   NULL
    ,CONSTRAINT FK_OrchestrationNodePipelinePrerequisite_OrchestrationNodeConfiguration FOREIGN KEY (OrchestrationNodeConfigurationRowId) REFERENCES pipe.OrchestrationNodeConfiguration(RowId)
    ,CONSTRAINT PK_OrchestrationNodePipelinePrerequisite PRIMARY KEY CLUSTERED (RowId)
);
GO

CREATE INDEX IX_OrchestrationNodePipelinePrerequisite_Id
    ON pipe.OrchestrationNodePipelinePrerequisite(Id);
GO

CREATE INDEX IX_OrchestrationNodePipelinePrerequisite_IsCurrent
    ON pipe.OrchestrationNodePipelinePrerequisite(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_OrchestrationNodePipelinePrerequisite_IsDeleted
    ON pipe.OrchestrationNodePipelinePrerequisite(IsDeleted);
GO

CREATE UNIQUE INDEX UX_OrchestrationNodePipelinePrerequisite_Id_Current
    ON pipe.OrchestrationNodePipelinePrerequisite(Id)
    WHERE IsCurrent = 1;
GO

CREATE UNIQUE INDEX UX_OrchestrationNodePipelinePrerequisite_Node_Pipeline_Prereq_Current
    ON pipe.OrchestrationNodePipelinePrerequisite(OrchestrationNodeConfigurationRowId, PipelineId, PrerequisitePipelineId)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_OrchestrationNodePipelinePrerequisite_NodeRowId
    ON pipe.OrchestrationNodePipelinePrerequisite(OrchestrationNodeConfigurationRowId)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by OrchestrationNodeConfigurationRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_OrchestrationNodePipelinePrerequisite_OrchestrationNodeConfigurationRowId
    ON pipe.OrchestrationNodePipelinePrerequisite(OrchestrationNodeConfigurationRowId);
GO
