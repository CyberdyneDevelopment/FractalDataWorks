-- FDW-1593. The OrganizationRole implementation: what a role an organization defines carries. Reached only through its domain row --
-- OrganizationRoleId is the Id of the domain row (FDW-4239), and so is Id: the implementation carries it twice, the second time so a row that belongs to the role names its owner by Id. OrganizationId is the
-- logical Id of the organization the role belongs to. RoleName is the name people see (the domain row's Name also carries the
-- organization). IsBuiltIn marks a role the organization was made with, which cannot be deleted. The role's permissions are the
-- cascade children in tenant.OrganizationRolePermission.
CREATE TABLE tenant.OrganizationRoleConfiguration
    (
         RowId                 INT IDENTITY(1,1) NOT NULL
        ,OrganizationId        UNIQUEIDENTIFIER   NOT NULL
        ,TenantId              UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,RoleName              VARCHAR(200)      NOT NULL
        ,IsBuiltIn             BIT                NOT NULL DEFAULT 0
        ,VisibilityGroupId     UNIQUEIDENTIFIER   NULL
        ,IsCurrent           BIT                NOT NULL DEFAULT 1
        ,IsDeleted           BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate       DATETIMEOFFSET     NULL
        ,CreateDate          DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy            VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf    VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate          DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy            VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf    VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        -- FDW-4239: the Id of the domain row, which every version of the role keeps; the rows that belong to the role (its permissions) hold it. Last in the table, where the in-place migration puts it.
        ,Id                    UNIQUEIDENTIFIER   NOT NULL
        -- FDW-4239: the Id of the OrganizationRole domain row, which every version of it keeps. Last in the table, where the in-place migration puts it. Id, above, holds the same value: it is how the rows that belong to the role name it.
        ,OrganizationRoleId UNIQUEIDENTIFIER NOT NULL
        ,CONSTRAINT PK_OrganizationRoleConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_OrganizationRoleConfiguration_IsCurrent
    ON tenant.OrganizationRoleConfiguration(IsCurrent);
GO

CREATE INDEX IX_OrganizationRoleConfiguration_IsDeleted
    ON tenant.OrganizationRoleConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_OrganizationRoleConfiguration_OrganizationRoleId_Current
    ON tenant.OrganizationRoleConfiguration(OrganizationRoleId)
    WHERE IsCurrent = 1;
GO

-- Why: a role name is unique within an organization among the roles that are live.
CREATE UNIQUE INDEX UX_OrganizationRoleConfiguration_OrganizationId_RoleName_Current
    ON tenant.OrganizationRoleConfiguration(OrganizationId, RoleName)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_OrganizationRoleConfiguration_Id
    ON tenant.OrganizationRoleConfiguration(Id);
GO

-- Why: one current version of a role per Id, which is what the rows that hold the Id join to.
CREATE UNIQUE INDEX UX_OrganizationRoleConfiguration_Id_Current
    ON tenant.OrganizationRoleConfiguration(Id)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_OrganizationRoleConfiguration_OrganizationId
    ON tenant.OrganizationRoleConfiguration(OrganizationId);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by OrganizationRoleId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_OrganizationRoleConfiguration_OrganizationRoleId
    ON tenant.OrganizationRoleConfiguration(OrganizationRoleId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The OrganizationRole configuration: the organization, name and whether it is built in; its description is a row of catalog.Description (FDW-6208).',
    @level0type = N'SCHEMA', @level0name = N'tenant',
    @level1type = N'TABLE',  @level1name = N'OrganizationRoleConfiguration';
GO

-- FDW-4239: the column holds the Id of tenant.OrganizationRole, the domain row this one is the body of, not its RowId. No FOREIGN KEY: that Id is unique only through a
-- filtered index, which a foreign key cannot reference. The property FdwOwner is how the datastore generator declares that the referenced row owns this one (DATASTORE-REPRESENTATION.md).
EXEC sys.sp_addextendedproperty @name = N'FdwOwner', @value = N'tenant.OrganizationRole',
    @level0type = N'SCHEMA', @level0name = N'tenant',
    @level1type = N'TABLE',  @level1name = N'OrganizationRoleConfiguration',
    @level2type = N'COLUMN', @level2name = N'OrganizationRoleId';
GO
