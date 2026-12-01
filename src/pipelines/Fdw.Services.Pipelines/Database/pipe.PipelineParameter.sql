-- FDW-1549 (DefaultText, FDW-1975: the value, as text of the parameter's own type, that a run which does not give the parameter uses; NULL means no default, and a required or list parameter has none). A parameter a graph pipeline declares at design time: a typed value whoever starts the run supplies by name, in scope in every step. ParameterType is a DataTypes option name. IsRequired says a run must supply it; an optional one a run leaves blank is absent (it has no default). IsReadOnly says no step may change it. IsList says the parameter holds a list: ParameterType is then the type of each item, and a run supplies a JSON array (FDW-1745). ShowsValue says the value a run is given for the parameter may be shown in the run's record (FDW-1756): the author opts in by stating 1, and a value that is not shown is recorded only as given. Description says what the parameter is for, for whoever starts or schedules the run.
CREATE TABLE pipe.PipelineParameter
    (
         RowId                                 INT IDENTITY(1,1)     NOT NULL
        ,Id                                    UNIQUEIDENTIFIER      NOT NULL
        ,GraphPipelineConfigurationRowId        INT                    NOT NULL
        ,[Name]                                 VARCHAR(256)           NOT NULL
        ,ParameterType                          VARCHAR(50)            NOT NULL
        ,IsRequired                             BIT                    NOT NULL
        ,IsReadOnly                             BIT                    NOT NULL
        ,IsList                                 BIT                    NOT NULL
        ,ShowsValue                             BIT                    NOT NULL
        ,DefaultText                            VARCHAR(4000)          NULL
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
        ,CONSTRAINT FK_PipelineParameter_GraphPipelineConfiguration FOREIGN KEY (GraphPipelineConfigurationRowId) REFERENCES pipe.GraphPipelineConfiguration(RowId)
        ,CONSTRAINT PK_PipelineParameter PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_PipelineParameter_Id
    ON pipe.PipelineParameter(Id);
GO

CREATE INDEX IX_PipelineParameter_IsCurrent
    ON pipe.PipelineParameter(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_PipelineParameter_IsDeleted
    ON pipe.PipelineParameter(IsDeleted);
GO

CREATE INDEX IX_PipelineParameter_GraphPipelineConfigurationRowId
    ON pipe.PipelineParameter(GraphPipelineConfigurationRowId);
GO

CREATE UNIQUE INDEX UX_PipelineParameter_Id_Current
    ON pipe.PipelineParameter(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_PipelineParameter_GraphPipelineConfigurationRowId_Name_Current
    ON pipe.PipelineParameter(GraphPipelineConfigurationRowId, [Name])
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_PipelineParameter_TenantId
    ON pipe.PipelineParameter(TenantId);
GO

EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'A parameter a graph pipeline declares at design time, with its type, whether a run must supply it and whether a step may change it (FDW-1549).', @level0type=N'SCHEMA', @level0name=N'pipe', @level1type=N'TABLE', @level1name=N'PipelineParameter';
GO
