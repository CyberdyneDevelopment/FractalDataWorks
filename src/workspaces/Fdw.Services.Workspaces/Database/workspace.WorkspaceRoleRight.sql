-- What one role of a workspace may do with the items of one type.
CREATE TABLE workspace.WorkspaceRoleRight
    (
         RowId                 INT IDENTITY(1,1) NOT NULL
        ,Id                    UNIQUEIDENTIFIER   NOT NULL
        ,[Name]                VARCHAR(200)       NOT NULL
        ,RoleName              VARCHAR(50)        NOT NULL
        ,ItemType              VARCHAR(50)        NOT NULL
        ,MayView               BIT                NOT NULL
        ,MayRead               BIT                NOT NULL
        ,MayAdd                BIT                NOT NULL
        ,MayManage             BIT                NOT NULL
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
        ,WorkspaceConfigurationId UNIQUEIDENTIFIER NOT NULL
        ,CONSTRAINT PK_WorkspaceRoleRight PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_WorkspaceRoleRight_Id
    ON workspace.WorkspaceRoleRight(Id);
GO

CREATE INDEX IX_WorkspaceRoleRight_IsCurrent
    ON workspace.WorkspaceRoleRight(IsCurrent);
GO

CREATE INDEX IX_WorkspaceRoleRight_IsDeleted
    ON workspace.WorkspaceRoleRight(IsDeleted);
GO

CREATE INDEX IX_WorkspaceRoleRight_WorkspaceConfigurationId
    ON workspace.WorkspaceRoleRight(WorkspaceConfigurationId);
GO

CREATE UNIQUE INDEX UX_WorkspaceRoleRight_Id_Current
    ON workspace.WorkspaceRoleRight(Id)
    WHERE IsCurrent = 1;
GO

CREATE UNIQUE INDEX UX_WorkspaceRoleRight_Owner_Current
    ON workspace.WorkspaceRoleRight(WorkspaceConfigurationId, RoleName, ItemType)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

-- FDW-4239: the column holds an Id, not a RowId. No FOREIGN KEY: that Id is unique only through a filtered index, which a foreign key cannot reference. The property
-- FdwOwner is how the datastore generator declares that the referenced row owns this one (DATASTORE-REPRESENTATION.md).
EXEC sys.sp_addextendedproperty @name = N'FdwOwner', @value = N'workspace.WorkspaceConfiguration',
    @level0type = N'SCHEMA', @level0name = N'workspace',
    @level1type = N'TABLE',  @level1name = N'WorkspaceRoleRight',
    @level2type = N'COLUMN', @level2name = N'WorkspaceConfigurationId';
GO
