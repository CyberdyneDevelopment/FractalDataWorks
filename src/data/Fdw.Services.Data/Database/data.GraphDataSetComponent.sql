-- One component of a Graph data set's graph (FDW-5286, FDW-5287): a source, a join, a lookup, a split, a union, a cross apply or a stage tool
-- (Filter, Sort, Aggregate, Calculate and so on). It has the shape of pipe.PipelineComponent for the kinds a data set graph allows, so the engine's
-- own component classes can read it, but it is its own table: pipe.PipelineComponent belongs to a pipeline and an existing table does not change for a
-- new kind. It has no column for what a Graph data set refuses -- a destination, an action (ExecuteSql, ExecutePipeline, Notify, SetVariable) or a loop
-- (DoWhile, ForEach, ForLoop) -- so no such component can be stored, and the refusal of one is by name when the graph is saved. ComponentType is a
-- ComponentTypes option name, not checked here. Every column belongs to the kinds the catalogue says take that setting and has no DEFAULT.
-- The graph's other parts (a component's field mappings, column lists and split outputs, and a stage tool's stage) are child tables of later slices.
CREATE TABLE data.GraphDataSetComponent
    (
         RowId                           INT IDENTITY(1,1) NOT NULL
        ,Id                              UNIQUEIDENTIFIER   NOT NULL
        ,GraphDataSetConfigurationRowId  INT                NOT NULL
        ,[Name]                          VARCHAR(256)       NOT NULL
        ,ComponentType                   VARCHAR(100)       NOT NULL
        ,DataSetName                     VARCHAR(200)       NULL
        ,DataStoreName                   VARCHAR(200)       NULL
        ,PathName                        VARCHAR(200)       NULL
        ,ContainerName                   VARCHAR(200)       NULL
        ,PhysicalPath                    VARCHAR(500)       NULL
        ,PhysicalName                    VARCHAR(500)       NULL
        ,TargetKind                      VARCHAR(50)        NULL
        ,FilesList                       VARCHAR(200)       NULL
        ,BatchSize                       INT                NULL
        ,JoinKind                        VARCHAR(50)        NULL
        ,RightPrefix                     VARCHAR(100)       NULL
        ,Routing                         VARCHAR(50)        NULL
        ,UnmatchedOutput                 VARCHAR(200)       NULL
        ,ErrorOutput                     VARCHAR(200)       NULL
        ,FieldName                       VARCHAR(256)       NULL
        ,TargetName                      VARCHAR(256)       NULL
        ,Delimiter                       VARCHAR(50)        NULL
        ,KeepsEmpty                      BIT                NULL
        ,ScriptText                      NVARCHAR(MAX)      NULL
        ,MaxRows                         INT                NULL
        -- Presentation only: where the builder draws the component. The engine never reads them.
        ,LayoutX                         INT                NULL
        ,LayoutY                         INT                NULL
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
        ,CONSTRAINT FK_GraphDataSetComponent_GraphDataSetConfiguration FOREIGN KEY (GraphDataSetConfigurationRowId) REFERENCES data.GraphDataSetConfiguration(RowId)
        ,CONSTRAINT CK_GraphDataSetComponent_Container CHECK ((ContainerName IS NULL AND PathName IS NULL) OR DataStoreName IS NOT NULL)
        ,CONSTRAINT CK_GraphDataSetComponent_Physical CHECK ((PhysicalPath IS NULL AND PhysicalName IS NULL) OR ContainerName IS NOT NULL OR DataSetName IS NOT NULL)
        -- TargetKind is a source's: a ContainerSource reads one Container, one File or the Files a list parameter names.
        ,CONSTRAINT CK_GraphDataSetComponent_TargetKind CHECK
            (
                (TargetKind IS NULL AND FilesList IS NULL)
                OR (ComponentType = 'ContainerSource' AND TargetKind IS NOT NULL AND (
                       (TargetKind = 'Container' AND PhysicalPath IS NULL AND PhysicalName IS NULL AND FilesList IS NULL)
                    OR (TargetKind = 'File' AND PhysicalName IS NOT NULL AND FilesList IS NULL)
                    OR (TargetKind = 'Files' AND FilesList IS NOT NULL AND PhysicalName IS NULL)))
            )
        ,CONSTRAINT CK_GraphDataSetComponent_BatchSize CHECK (BatchSize IS NULL OR BatchSize >= 1)
        ,CONSTRAINT PK_GraphDataSetComponent PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_GraphDataSetComponent_Id
    ON data.GraphDataSetComponent(Id);
GO

CREATE INDEX IX_GraphDataSetComponent_GraphDataSetConfigurationRowId
    ON data.GraphDataSetComponent(GraphDataSetConfigurationRowId);
GO

CREATE INDEX IX_GraphDataSetComponent_IsCurrent
    ON data.GraphDataSetComponent(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_GraphDataSetComponent_IsDeleted
    ON data.GraphDataSetComponent(IsDeleted);
GO

CREATE UNIQUE INDEX UX_GraphDataSetComponent_Id_Current
    ON data.GraphDataSetComponent(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_GraphDataSetComponent_Config_Name_Current
    ON data.GraphDataSetComponent(GraphDataSetConfigurationRowId, [Name])
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_GraphDataSetComponent_TenantId
    ON data.GraphDataSetComponent(TenantId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'One component of a Graph data set''s graph (FDW-5287).',
    @level0type = N'SCHEMA', @level0name = N'data',
    @level1type = N'TABLE',  @level1name = N'GraphDataSetComponent';
GO
