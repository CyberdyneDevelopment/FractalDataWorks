-- Why: An edge on the workspace map. NOT data.DataSetJoin, which describes how one compound set
-- assembles its own sources — a relationship is a claim about the model that holds whether or not
-- anything joins on it. Both field references are nullable because the map shows the unresolved
-- state ("customer_id 1->N, join key not defined") as a first-class thing.
CREATE TABLE workspace.WorkspaceRelationship
    (
         RowId                 INT IDENTITY(1,1) NOT NULL
        ,Id                    UNIQUEIDENTIFIER   NOT NULL
        ,[Name]                VARCHAR(200)      NOT NULL
        ,LeftDataSetId         UNIQUEIDENTIFIER   NOT NULL
        ,LeftFieldId           UNIQUEIDENTIFIER   NULL
        ,RightDataSetId        UNIQUEIDENTIFIER   NOT NULL
        ,RightFieldId          UNIQUEIDENTIFIER   NULL
        ,Cardinality           VARCHAR(50)       NOT NULL
        ,TenantId              UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId     UNIQUEIDENTIFIER   NULL
        ,IsCurrent             BIT                NOT NULL DEFAULT 1
        ,IsDeleted             BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate         DATETIMEOFFSET     NULL
        ,CreateDate            DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy              VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf      VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate            DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy              VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf      VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        -- FDW-4239: the Id of the workspace, which a save of the workspace keeps. Last in the table, where the in-place migration puts it.
        ,WorkspaceConfigurationId UNIQUEIDENTIFIER NOT NULL
        ,CONSTRAINT PK_WorkspaceRelationship PRIMARY KEY CLUSTERED (RowId)
    );
GO

ALTER TABLE workspace.WorkspaceRelationship
    ADD CONSTRAINT CK_WorkspaceRelationship_Cardinality
    CHECK (Cardinality IN ('OneToOne', 'OneToMany', 'ManyToMany'));
GO

CREATE INDEX IX_WorkspaceRelationship_Id
    ON workspace.WorkspaceRelationship(Id);
GO

CREATE INDEX IX_WorkspaceRelationship_IsCurrent
    ON workspace.WorkspaceRelationship(IsCurrent);
GO

CREATE INDEX IX_WorkspaceRelationship_IsDeleted
    ON workspace.WorkspaceRelationship(IsDeleted);
GO

CREATE UNIQUE INDEX UX_WorkspaceRelationship_Id_Current
    ON workspace.WorkspaceRelationship(Id)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_WorkspaceRelationship_WorkspaceId
    ON workspace.WorkspaceRelationship(WorkspaceConfigurationId);
GO

CREATE INDEX IX_WorkspaceRelationship_LeftDataSetId
    ON workspace.WorkspaceRelationship(LeftDataSetId);
GO

CREATE INDEX IX_WorkspaceRelationship_RightDataSetId
    ON workspace.WorkspaceRelationship(RightDataSetId);
GO

-- FDW-4239: the column holds the Id of the workspace (the Id of its row in workspace.DataWorkspaceConfiguration or workspace.DataDevelopmentWorkspaceConfiguration), not a RowId. No FOREIGN KEY: that Id is unique only through a filtered
-- index, which a foreign key cannot reference. The property FdwOwner is how the datastore generator declares that the referenced row owns this one (DATASTORE-REPRESENTATION.md).
EXEC sys.sp_addextendedproperty @name = N'FdwOwner', @value = N'workspace.DataWorkspaceConfiguration,workspace.DataDevelopmentWorkspaceConfiguration',
    @level0type = N'SCHEMA', @level0name = N'workspace',
    @level1type = N'TABLE',  @level1name = N'WorkspaceRelationship',
    @level2type = N'COLUMN', @level2name = N'WorkspaceConfigurationId';
GO
