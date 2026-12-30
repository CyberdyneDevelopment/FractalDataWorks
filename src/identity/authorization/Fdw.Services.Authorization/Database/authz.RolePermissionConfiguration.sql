-- The RolePermission implementation: everything a RolePermission carries. Reached only through its domain row --
-- RolePermissionId is the Id of the domain row (FDW-4239); the implementation carries no Id of its own.
CREATE TABLE authz.RolePermissionConfiguration
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,RoleId               UNIQUEIDENTIFIER   NOT NULL
        ,PermissionId         UNIQUEIDENTIFIER   NOT NULL
        ,AssignedBy           VARCHAR(128)      NULL
        ,AssignedAt           DATETIMEOFFSET     NULL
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
        -- FDW-4239: the Id of the RolePermission domain row, which every version of it keeps. Last in the table, where the in-place migration puts it.
        ,RolePermissionId UNIQUEIDENTIFIER NOT NULL
        ,CONSTRAINT PK_RolePermissionConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_RolePermissionConfiguration_IsCurrent
    ON authz.RolePermissionConfiguration(IsCurrent);
GO

CREATE INDEX IX_RolePermissionConfiguration_IsDeleted
    ON authz.RolePermissionConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_RolePermissionConfiguration_RolePermissionId_Current
    ON authz.RolePermissionConfiguration(RolePermissionId)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_RolePermissionConfiguration_PermissionId
    ON authz.RolePermissionConfiguration(PermissionId);
GO

CREATE INDEX IX_RolePermissionConfiguration_RoleId
    ON authz.RolePermissionConfiguration(RoleId);
GO

CREATE UNIQUE INDEX UX_RolePermissionConfiguration_RoleId_PermissionId_Current
    ON authz.RolePermissionConfiguration(RoleId, PermissionId)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_RolePermissionConfiguration_TenantId
    ON authz.RolePermissionConfiguration(TenantId);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by RolePermissionId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_RolePermissionConfiguration_RolePermissionId
    ON authz.RolePermissionConfiguration(RolePermissionId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The RolePermission configuration.',
    @level0type = N'SCHEMA', @level0name = N'authz',
    @level1type = N'TABLE',  @level1name = N'RolePermissionConfiguration';
GO

-- FDW-4239: the column holds the Id of authz.RolePermission, the domain row this one is the body of, not its RowId. No FOREIGN KEY: that Id is unique only through a
-- filtered index, which a foreign key cannot reference. The property FdwOwner is how the datastore generator declares that the referenced row owns this one (DATASTORE-REPRESENTATION.md).
EXEC sys.sp_addextendedproperty @name = N'FdwOwner', @value = N'authz.RolePermission',
    @level0type = N'SCHEMA', @level0name = N'authz',
    @level1type = N'TABLE',  @level1name = N'RolePermissionConfiguration',
    @level2type = N'COLUMN', @level2name = N'RolePermissionId';
GO
