-- A type of item a workspace template may hold.
CREATE TABLE workspace.WorkspaceTemplateItemType
    (
         RowId                 INT IDENTITY(1,1) NOT NULL
        ,Id                    UNIQUEIDENTIFIER   NOT NULL
        ,[Name]                VARCHAR(200)       NOT NULL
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
        -- FDW-4239: the durable Id of the owner, which a save of it keeps.
        ,WorkspaceTemplateConfigurationId UNIQUEIDENTIFIER NOT NULL
        ,CONSTRAINT PK_WorkspaceTemplateItemType PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_WorkspaceTemplateItemType_Id
    ON workspace.WorkspaceTemplateItemType(Id);
GO

CREATE INDEX IX_WorkspaceTemplateItemType_IsCurrent
    ON workspace.WorkspaceTemplateItemType(IsCurrent);
GO

CREATE INDEX IX_WorkspaceTemplateItemType_IsDeleted
    ON workspace.WorkspaceTemplateItemType(IsDeleted);
GO

CREATE INDEX IX_WorkspaceTemplateItemType_WorkspaceTemplateConfigurationId
    ON workspace.WorkspaceTemplateItemType(WorkspaceTemplateConfigurationId);
GO

CREATE UNIQUE INDEX UX_WorkspaceTemplateItemType_Id_Current
    ON workspace.WorkspaceTemplateItemType(Id)
    WHERE IsCurrent = 1;
GO

CREATE UNIQUE INDEX UX_WorkspaceTemplateItemType_Owner_Current
    ON workspace.WorkspaceTemplateItemType(WorkspaceTemplateConfigurationId, [Name])
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

-- FDW-4239: the column holds an Id, not a RowId. No FOREIGN KEY: that Id is unique only through a filtered index, which a foreign key cannot reference. The property
-- FdwOwner is how the datastore generator declares that the referenced row owns this one (DATASTORE-REPRESENTATION.md).
EXEC sys.sp_addextendedproperty @name = N'FdwOwner', @value = N'workspace.WorkspaceTemplateConfiguration',
    @level0type = N'SCHEMA', @level0name = N'workspace',
    @level1type = N'TABLE',  @level1name = N'WorkspaceTemplateItemType',
    @level2type = N'COLUMN', @level2name = N'WorkspaceTemplateConfigurationId';
GO
