-- The Permission implementation. A permission carries nothing beyond the fields its list shows, and
-- those live on authz.Permission (FDW-1002), so this row holds only the key to its domain row.
-- Reached only through its domain row -- PermissionRowId is the foreign key to it; the implementation
-- carries no Id of its own.
CREATE TABLE authz.PermissionConfiguration
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,PermissionRowId   INT                NOT NULL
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
        ,CONSTRAINT FK_PermissionConfiguration_Permission FOREIGN KEY (PermissionRowId) REFERENCES authz.Permission(RowId)
        ,CONSTRAINT PK_PermissionConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_PermissionConfiguration_IsCurrent
    ON authz.PermissionConfiguration(IsCurrent);
GO

CREATE INDEX IX_PermissionConfiguration_IsDeleted
    ON authz.PermissionConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_PermissionConfiguration_PermissionRowId_Current
    ON authz.PermissionConfiguration(PermissionRowId)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_PermissionConfiguration_TenantId
    ON authz.PermissionConfiguration(TenantId);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by PermissionRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_PermissionConfiguration_PermissionRowId
    ON authz.PermissionConfiguration(PermissionRowId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The Permission configuration.',
    @level0type = N'SCHEMA', @level0name = N'authz',
    @level1type = N'TABLE',  @level1name = N'PermissionConfiguration';
GO
