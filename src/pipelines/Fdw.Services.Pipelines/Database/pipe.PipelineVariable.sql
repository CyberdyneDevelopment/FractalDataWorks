-- FDW-1403. A variable a graph pipeline declares: named values set and read during the run, in scope in every step. DataType is a DataTypes option name; ValueText is the starting value as text and NULL when the variable starts null.
CREATE TABLE pipe.PipelineVariable
    (
         RowId                                 INT IDENTITY(1,1)     NOT NULL
        ,Id                                    UNIQUEIDENTIFIER      NOT NULL
        ,GraphPipelineConfigurationRowId        INT                    NOT NULL
        ,[Name]                                 VARCHAR(256)           NOT NULL
        ,DataType                               VARCHAR(50)            NOT NULL
        ,ValueText                              VARCHAR(4000)          NULL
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
        ,CONSTRAINT FK_PipelineVariable_GraphPipelineConfiguration FOREIGN KEY (GraphPipelineConfigurationRowId) REFERENCES pipe.GraphPipelineConfiguration(RowId)
        ,CONSTRAINT PK_PipelineVariable PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_PipelineVariable_Id
    ON pipe.PipelineVariable(Id);
GO

CREATE INDEX IX_PipelineVariable_IsCurrent
    ON pipe.PipelineVariable(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_PipelineVariable_IsDeleted
    ON pipe.PipelineVariable(IsDeleted);
GO

CREATE INDEX IX_PipelineVariable_GraphPipelineConfigurationRowId
    ON pipe.PipelineVariable(GraphPipelineConfigurationRowId);
GO

CREATE UNIQUE INDEX UX_PipelineVariable_Id_Current
    ON pipe.PipelineVariable(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_PipelineVariable_GraphPipelineConfigurationRowId_Name_Current
    ON pipe.PipelineVariable(GraphPipelineConfigurationRowId, [Name])
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_PipelineVariable_TenantId
    ON pipe.PipelineVariable(TenantId);
GO

EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'A variable a graph pipeline declares, with its type and starting value (FDW-1403).', @level0type=N'SCHEMA', @level0name=N'pipe', @level1type=N'TABLE', @level1name=N'PipelineVariable';
GO
