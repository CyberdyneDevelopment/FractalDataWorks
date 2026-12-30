-- FDW-6136 (story 6, named typed outputs). An output a graph pipeline gives back to the pipeline that starts it: a name the starter reads it by, the variable of the graph that holds it when the run ends, and its data type. It is a child of the graph like pipe.PipelineVariable; the type is stated (a DataTypes option name), never taken from the variable at run time. No DDL default stands for "not an output": a variable that is not named here is not one.
CREATE TABLE pipe.PipelineOutput
    (
         RowId                                 INT IDENTITY(1,1)     NOT NULL
        ,Id                                    UNIQUEIDENTIFIER      NOT NULL
        ,GraphPipelineConfigurationRowId        INT                    NOT NULL
        ,[Name]                                 VARCHAR(256)           NOT NULL
        ,VariableName                           VARCHAR(256)           NOT NULL
        ,DataType                               VARCHAR(50)            NOT NULL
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
        ,CONSTRAINT FK_PipelineOutput_GraphPipelineConfiguration FOREIGN KEY (GraphPipelineConfigurationRowId) REFERENCES pipe.GraphPipelineConfiguration(RowId)
        ,CONSTRAINT PK_PipelineOutput PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_PipelineOutput_Id
    ON pipe.PipelineOutput(Id);
GO

CREATE INDEX IX_PipelineOutput_IsCurrent
    ON pipe.PipelineOutput(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_PipelineOutput_IsDeleted
    ON pipe.PipelineOutput(IsDeleted);
GO

CREATE INDEX IX_PipelineOutput_GraphPipelineConfigurationRowId
    ON pipe.PipelineOutput(GraphPipelineConfigurationRowId);
GO

CREATE UNIQUE INDEX UX_PipelineOutput_Id_Current
    ON pipe.PipelineOutput(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_PipelineOutput_GraphPipelineConfigurationRowId_Name_Current
    ON pipe.PipelineOutput(GraphPipelineConfigurationRowId, [Name])
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_PipelineOutput_TenantId
    ON pipe.PipelineOutput(TenantId);
GO

EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'An output a graph pipeline gives back to the pipeline that starts it: its name, the variable that holds it and its data type (FDW-6136).', @level0type=N'SCHEMA', @level0name=N'pipe', @level1type=N'TABLE', @level1name=N'PipelineOutput';
GO
