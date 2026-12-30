-- The UserRole implementation: everything a UserRole carries. Reached only through its domain row --
-- UserRoleId is the Id of the domain row (FDW-4239); the implementation carries no Id of its own.
CREATE TABLE authz.UserRoleConfiguration
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,UserId         VARCHAR(256)      NOT NULL
        ,RoleId         UNIQUEIDENTIFIER   NOT NULL
        ,AssignedBy     VARCHAR(128)      NULL
        ,AssignedAt     DATETIMEOFFSET     NULL
        ,ExpiresAt      DATETIMEOFFSET     NULL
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
        -- FDW-4239: the Id of the UserRole domain row, which every version of it keeps. Last in the table, where the in-place migration puts it.
        ,UserRoleId UNIQUEIDENTIFIER NOT NULL
        ,CONSTRAINT PK_UserRoleConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_UserRoleConfiguration_IsCurrent
    ON authz.UserRoleConfiguration(IsCurrent);
GO

CREATE INDEX IX_UserRoleConfiguration_IsDeleted
    ON authz.UserRoleConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_UserRoleConfiguration_UserRoleId_Current
    ON authz.UserRoleConfiguration(UserRoleId)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_UserRoleConfiguration_RoleId
    ON authz.UserRoleConfiguration(RoleId);
GO

CREATE INDEX IX_UserRoleConfiguration_TenantId
    ON authz.UserRoleConfiguration(TenantId);
GO

CREATE INDEX IX_UserRoleConfiguration_UserId
    ON authz.UserRoleConfiguration(UserId);
GO

-- Why TenantId is part of the key: a role is held PER TENANT (FDW-825). A user can be a User in
-- AFC and a User in NFC -- two assignments of the same role -- and a token carries only the
-- roles held in the tenant it was issued for. Keyed on (UserId, RoleId) alone, the second
-- membership's role could not be recorded at all.
CREATE UNIQUE INDEX UX_UserRoleConfiguration_UserId_RoleId_TenantId_Current
    ON authz.UserRoleConfiguration(UserId, RoleId, TenantId)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by UserRoleId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_UserRoleConfiguration_UserRoleId
    ON authz.UserRoleConfiguration(UserRoleId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The UserRole configuration.',
    @level0type = N'SCHEMA', @level0name = N'authz',
    @level1type = N'TABLE',  @level1name = N'UserRoleConfiguration';
GO

-- FDW-4239: the column holds the Id of authz.UserRole, the domain row this one is the body of, not its RowId. No FOREIGN KEY: that Id is unique only through a
-- filtered index, which a foreign key cannot reference. The property FdwOwner is how the datastore generator declares that the referenced row owns this one (DATASTORE-REPRESENTATION.md).
EXEC sys.sp_addextendedproperty @name = N'FdwOwner', @value = N'authz.UserRole',
    @level0type = N'SCHEMA', @level0name = N'authz',
    @level1type = N'TABLE',  @level1name = N'UserRoleConfiguration',
    @level2type = N'COLUMN', @level2name = N'UserRoleId';
GO
