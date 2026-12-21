-- The UserTenants implementation: everything a UserTenants carries. Reached only through its domain row --
-- UserTenantsId is the Id of the domain row (FDW-4239); the implementation carries no Id of its own.
CREATE TABLE tenant.UserTenantsConfiguration
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,UserId            UNIQUEIDENTIFIER   NOT NULL
        ,IsDefault         BIT                NOT NULL DEFAULT 0
        ,DefaultOrganizationId UNIQUEIDENTIFIER NULL   -- the department the person lands in at sign-in (FDW-2938); NULL means none marked, so the sign-in starts in the tenant with no department
        ,TenantId            UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId   UNIQUEIDENTIFIER   NULL
        ,IsCurrent           BIT                NOT NULL DEFAULT 1
        ,IsDeleted           BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate       DATETIMEOFFSET     NULL
        ,CreateDate          DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy            VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf    VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate          DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy            VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf    VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        -- FDW-4239: the Id of the UserTenants domain row, which every version of it keeps. Last in the table, where the in-place migration puts it.
        ,UserTenantsId UNIQUEIDENTIFIER NOT NULL
        ,CONSTRAINT PK_UserTenantsConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_UserTenantsConfiguration_IsCurrent
    ON tenant.UserTenantsConfiguration(IsCurrent);
GO

CREATE INDEX IX_UserTenantsConfiguration_IsDeleted
    ON tenant.UserTenantsConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_UserTenantsConfiguration_UserTenantsId_Current
    ON tenant.UserTenantsConfiguration(UserTenantsId)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_UserTenantsConfiguration_UserId
    ON tenant.UserTenantsConfiguration(UserId);
GO

CREATE INDEX IX_UserTenantsConfiguration_TenantId
    ON tenant.UserTenantsConfiguration(TenantId);
GO

CREATE UNIQUE INDEX UX_UserTenantsConfiguration_UserId_Current
    ON tenant.UserTenantsConfiguration(UserId)
    WHERE IsDefault = 1 AND IsCurrent = 1 AND IsDeleted = 0;
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by UserTenantsId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_UserTenantsConfiguration_UserTenantsId
    ON tenant.UserTenantsConfiguration(UserTenantsId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The UserTenants configuration.',
    @level0type = N'SCHEMA', @level0name = N'tenant',
    @level1type = N'TABLE',  @level1name = N'UserTenantsConfiguration';
GO

-- FDW-4239: the column holds the Id of tenant.UserTenants, the domain row this one is the body of, not its RowId. No FOREIGN KEY: that Id is unique only through a
-- filtered index, which a foreign key cannot reference. The property FdwOwner is how the datastore generator declares that the referenced row owns this one (DATASTORE-REPRESENTATION.md).
EXEC sys.sp_addextendedproperty @name = N'FdwOwner', @value = N'tenant.UserTenants',
    @level0type = N'SCHEMA', @level0name = N'tenant',
    @level1type = N'TABLE',  @level1name = N'UserTenantsConfiguration',
    @level2type = N'COLUMN', @level2name = N'UserTenantsId';
GO
