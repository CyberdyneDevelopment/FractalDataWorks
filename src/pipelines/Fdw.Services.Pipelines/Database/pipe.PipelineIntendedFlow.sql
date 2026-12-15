-- The intended flows of an abstract pipeline (FDW-8724): what a Graph pipeline with no components says it will read and write before its steps are built.
-- A flow is a direction (Reads or Writes) and a target: a data set, a data store or a container of a data store, named by name.
-- It is part of the definition: it is saved, versioned and read back with the Graph pipeline, shown in the planning view marked intended, and refused a run by
-- name. The save that gives the pipeline components carries none, so they are replaced (the pipeline is not recreated). A flow never makes a pipeline
-- runnable. Owned by one pipe.GraphPipelineConfiguration row through GraphPipelineConfigurationRowId, as pipe.PipelineDroppedOutput is.
-- No foreign key to a data set or a data store: a target can be external and not registered, and an abstract pipeline can point at an abstract data set or store.
CREATE TABLE pipe.PipelineIntendedFlow
    (
         RowId                                 INT IDENTITY(1,1)     NOT NULL
        ,Id                                    UNIQUEIDENTIFIER      NOT NULL
        ,GraphPipelineConfigurationRowId       INT                   NOT NULL
        -- The name of a PipelineFlowDirections option (Reads, Writes). The lists are TypeCollections, so there is no CHECK over the names.
        ,Direction                             VARCHAR(50)           NOT NULL
        -- The name of a PipelineFlowTargets option (DataSet, DataStore, Container).
        ,TargetKind                            VARCHAR(50)           NOT NULL
        -- A DataSet target names the data set; a DataStore target names the store; a Container target names the store, the path and the container.
        ,DataSetName                           VARCHAR(200)          NULL
        ,DataStoreName                         VARCHAR(200)          NULL
        ,PathName                              VARCHAR(200)          NULL
        ,ContainerName                         VARCHAR(200)          NULL
        ,Note                                  VARCHAR(MAX)          NULL
        ,Ordinal                               INT                   NOT NULL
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
        ,CONSTRAINT FK_PipelineIntendedFlow_GraphPipelineConfiguration FOREIGN KEY (GraphPipelineConfigurationRowId) REFERENCES pipe.GraphPipelineConfiguration(RowId)
        -- Written so that a kind added to the collection later stays open: each CHECK binds only the kind it names.
        ,CONSTRAINT CK_PipelineIntendedFlow_DataSet CHECK (TargetKind <> 'DataSet' OR (DataSetName IS NOT NULL AND DataStoreName IS NULL AND PathName IS NULL AND ContainerName IS NULL))
        ,CONSTRAINT CK_PipelineIntendedFlow_DataStore CHECK (TargetKind <> 'DataStore' OR (DataStoreName IS NOT NULL AND DataSetName IS NULL AND PathName IS NULL AND ContainerName IS NULL))
        ,CONSTRAINT CK_PipelineIntendedFlow_Container CHECK (TargetKind <> 'Container' OR (DataStoreName IS NOT NULL AND PathName IS NOT NULL AND ContainerName IS NOT NULL AND DataSetName IS NULL))
        ,CONSTRAINT PK_PipelineIntendedFlow PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_PipelineIntendedFlow_Id
    ON pipe.PipelineIntendedFlow(Id);
GO

CREATE INDEX IX_PipelineIntendedFlow_IsCurrent
    ON pipe.PipelineIntendedFlow(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_PipelineIntendedFlow_IsDeleted
    ON pipe.PipelineIntendedFlow(IsDeleted);
GO

CREATE INDEX IX_PipelineIntendedFlow_GraphPipelineConfigurationRowId
    ON pipe.PipelineIntendedFlow(GraphPipelineConfigurationRowId);
GO

CREATE UNIQUE INDEX UX_PipelineIntendedFlow_Id_Current
    ON pipe.PipelineIntendedFlow(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_PipelineIntendedFlow_TenantId
    ON pipe.PipelineIntendedFlow(TenantId);
GO

EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'What an abstract pipeline says it will read and write: a direction and a target (a data set, a data store or a container), named by name, with no foreign key (FDW-8724).', @level0type=N'SCHEMA', @level0name=N'pipe', @level1type=N'TABLE', @level1name=N'PipelineIntendedFlow';
GO
