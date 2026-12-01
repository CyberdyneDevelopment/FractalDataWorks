-- FDW-1593. One permission a role an organization defines carries: a cascade child of tenant.OrganizationRoleConfiguration. Giving a
-- person the role writes one tenant.TenantOrgAccess row per permission here. A role carries at least one permission, because the
-- row-security filters admit a person to an organization by having any current access row for it.
CREATE TABLE tenant.OrganizationRolePermission
    (
         RowId                                INT IDENTITY(1,1) NOT NULL
        ,Id                                   UNIQUEIDENTIFIER   NOT NULL
        ,PermissionName                       VARCHAR(200)      NOT NULL
        ,TenantId                             UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId                    UNIQUEIDENTIFIER   NULL
        ,IsCurrent           BIT                NOT NULL DEFAULT 1
        ,IsDeleted           BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate       DATETIMEOFFSET     NULL
        ,CreateDate          DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy            VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf    VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate          DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy            VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf    VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        -- FDW-4239: the Id of the role, which a save of the role keeps. Last in the table, where the in-place migration puts it.
        ,OrganizationRoleConfigurationId UNIQUEIDENTIFIER NOT NULL
        ,CONSTRAINT PK_OrganizationRolePermission PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_OrganizationRolePermission_Id
    ON tenant.OrganizationRolePermission(Id);
GO

CREATE INDEX IX_OrganizationRolePermission_IsCurrent
    ON tenant.OrganizationRolePermission(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_OrganizationRolePermission_IsDeleted
    ON tenant.OrganizationRolePermission(IsDeleted);
GO

CREATE INDEX IX_OrganizationRolePermission_OrganizationRoleConfigurationId
    ON tenant.OrganizationRolePermission(OrganizationRoleConfigurationId);
GO

-- Why: a permission is in a role once.
CREATE UNIQUE INDEX UX_OrganizationRolePermission_Role_Permission_Current
    ON tenant.OrganizationRolePermission(OrganizationRoleConfigurationId, PermissionName)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'A permission a role an organization defines carries.',
    @level0type = N'SCHEMA', @level0name = N'tenant',
    @level1type = N'TABLE',  @level1name = N'OrganizationRolePermission';
GO

-- FDW-4239: the column holds the Id of tenant.OrganizationRoleConfiguration, not its RowId. No FOREIGN KEY: that Id is unique only through a filtered
-- index, which a foreign key cannot reference. The property FdwOwner is how the datastore generator declares that the referenced row owns this one (DATASTORE-REPRESENTATION.md).
EXEC sys.sp_addextendedproperty @name = N'FdwOwner', @value = N'tenant.OrganizationRoleConfiguration',
    @level0type = N'SCHEMA', @level0name = N'tenant',
    @level1type = N'TABLE',  @level1name = N'OrganizationRolePermission',
    @level2type = N'COLUMN', @level2name = N'OrganizationRoleConfigurationId';
GO
