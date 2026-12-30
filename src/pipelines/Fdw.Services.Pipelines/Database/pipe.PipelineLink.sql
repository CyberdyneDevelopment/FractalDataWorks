-- FDW-1396 (FDW-2041: a link belongs to the pipeline, whose components are one list; both ends share a parent). One link of a graph pipeline: an output node of one component feeding an input node of another. One output may feed several inputs by several links; an input takes exactly one link. Components are named, and unique by name within the graph.
CREATE TABLE pipe.PipelineLink
    (
         RowId                                 INT IDENTITY(1,1)     NOT NULL
        ,Id                                    UNIQUEIDENTIFIER      NOT NULL
        ,GraphPipelineConfigurationRowId       INT                   NOT NULL
        ,FromComponent                          VARCHAR(256)           NOT NULL
        ,FromOutput                             VARCHAR(200)           NOT NULL
        ,ToComponent                            VARCHAR(256)           NOT NULL
        ,ToInput                                VARCHAR(200)           NOT NULL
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
        ,CONSTRAINT FK_PipelineLink_GraphPipelineConfiguration FOREIGN KEY (GraphPipelineConfigurationRowId) REFERENCES pipe.GraphPipelineConfiguration(RowId)
        ,CONSTRAINT PK_PipelineLink PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_PipelineLink_Id
    ON pipe.PipelineLink(Id);
GO

CREATE INDEX IX_PipelineLink_IsCurrent
    ON pipe.PipelineLink(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_PipelineLink_IsDeleted
    ON pipe.PipelineLink(IsDeleted);
GO

CREATE INDEX IX_PipelineLink_GraphPipelineConfigurationRowId
    ON pipe.PipelineLink(GraphPipelineConfigurationRowId);
GO

CREATE UNIQUE INDEX UX_PipelineLink_Id_Current
    ON pipe.PipelineLink(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_PipelineLink_GraphPipelineConfigurationRowId_ToComponent_ToInput_Current
    ON pipe.PipelineLink(GraphPipelineConfigurationRowId, ToComponent, ToInput)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_PipelineLink_GraphPipelineConfigurationRowId_FromComponent_FromOutput_ToComponent_ToInput_Current
    ON pipe.PipelineLink(GraphPipelineConfigurationRowId, FromComponent, FromOutput, ToComponent, ToInput)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_PipelineLink_TenantId
    ON pipe.PipelineLink(TenantId);
GO

EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'One link of a graph pipeline: an output node of one component feeding an input node of another (FDW-1396).', @level0type=N'SCHEMA', @level0name=N'pipe', @level1type=N'TABLE', @level1name=N'PipelineLink';
GO
