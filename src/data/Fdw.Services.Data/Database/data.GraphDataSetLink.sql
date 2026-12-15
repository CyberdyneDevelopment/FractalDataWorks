-- One link of a Graph data set's graph (FDW-5287): an output node of one component feeding an input node of another, as pipe.PipelineLink is for a
-- pipeline. One output may feed several inputs by several links; an input takes exactly one link. Components are named, and unique by name within the graph.
CREATE TABLE data.GraphDataSetLink
    (
         RowId                           INT IDENTITY(1,1) NOT NULL
        ,Id                              UNIQUEIDENTIFIER   NOT NULL
        ,GraphDataSetConfigurationRowId  INT                NOT NULL
        ,FromComponent                   VARCHAR(256)       NOT NULL
        ,FromOutput                      VARCHAR(200)       NOT NULL
        ,ToComponent                     VARCHAR(256)       NOT NULL
        ,ToInput                         VARCHAR(200)       NOT NULL
        ,TenantId           UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId  UNIQUEIDENTIFIER   NULL
        ,IsCurrent          BIT                NOT NULL DEFAULT 1
        ,IsDeleted          BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate      DATETIMEOFFSET     NULL
        ,CreateDate         DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy           VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf   VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,ModifyDate         DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy           VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf   VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_GraphDataSetLink_GraphDataSetConfiguration FOREIGN KEY (GraphDataSetConfigurationRowId) REFERENCES data.GraphDataSetConfiguration(RowId)
        ,CONSTRAINT PK_GraphDataSetLink PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_GraphDataSetLink_Id
    ON data.GraphDataSetLink(Id);
GO

CREATE INDEX IX_GraphDataSetLink_GraphDataSetConfigurationRowId
    ON data.GraphDataSetLink(GraphDataSetConfigurationRowId);
GO

CREATE INDEX IX_GraphDataSetLink_IsCurrent
    ON data.GraphDataSetLink(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_GraphDataSetLink_IsDeleted
    ON data.GraphDataSetLink(IsDeleted);
GO

CREATE UNIQUE INDEX UX_GraphDataSetLink_Id_Current
    ON data.GraphDataSetLink(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_GraphDataSetLink_Config_ToComponent_ToInput_Current
    ON data.GraphDataSetLink(GraphDataSetConfigurationRowId, ToComponent, ToInput)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_GraphDataSetLink_Config_From_To_Current
    ON data.GraphDataSetLink(GraphDataSetConfigurationRowId, FromComponent, FromOutput, ToComponent, ToInput)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_GraphDataSetLink_TenantId
    ON data.GraphDataSetLink(TenantId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'One link of a Graph data set''s graph (FDW-5287).',
    @level0type = N'SCHEMA', @level0name = N'data',
    @level1type = N'TABLE',  @level1name = N'GraphDataSetLink';
GO
