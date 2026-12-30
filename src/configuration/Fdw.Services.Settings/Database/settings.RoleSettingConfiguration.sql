-- The RoleSetting implementation: everything a RoleSetting carries. Reached only through its domain row --
-- RoleSettingRowId is the foreign key to the domain row; the implementation carries no Id of its own.
CREATE TABLE settings.RoleSettingConfiguration
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,RoleSettingRowId  INT                NOT NULL
        ,TenantRowId       INT   NOT NULL
        ,RoleName          VARCHAR(256)      NOT NULL
        ,SettingName       VARCHAR(256)      NOT NULL
        ,SettingValue      VARCHAR(MAX)      NOT NULL
        ,IsActive          BIT                NOT NULL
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
        ,CONSTRAINT FK_RoleSettingConfiguration_RoleSetting FOREIGN KEY (RoleSettingRowId) REFERENCES settings.RoleSetting(RowId)
        ,CONSTRAINT FK_RoleSettingConfiguration_Tenants FOREIGN KEY (TenantRowId) REFERENCES tenant.Tenants(RowId)
        ,CONSTRAINT PK_RoleSettingConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by TenantRowId under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_RoleSettingConfiguration_TenantRowId
    ON settings.RoleSettingConfiguration(TenantRowId);
GO

-- FDW-9487: the configuration providers read this table by Id under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_RoleSettingConfiguration_Id
    ON settings.RoleSettingConfiguration(Id);
GO

CREATE INDEX IX_RoleSettingConfiguration_IsCurrent
    ON settings.RoleSettingConfiguration(IsCurrent);
GO

CREATE INDEX IX_RoleSettingConfiguration_IsDeleted
    ON settings.RoleSettingConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_RoleSettingConfiguration_RoleSettingRowId_Current
    ON settings.RoleSettingConfiguration(RoleSettingRowId)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_RoleSettingConfiguration_TenantId
    ON settings.RoleSettingConfiguration(TenantId);
GO

CREATE INDEX IX_RoleSettingConfiguration_RoleName
    ON settings.RoleSettingConfiguration(RoleName);
GO

CREATE INDEX IX_RoleSettingConfiguration_SettingName
    ON settings.RoleSettingConfiguration(SettingName);
GO

CREATE UNIQUE INDEX UX_RoleSettingConfiguration_TenantId_RoleName_SettingName_Current
    ON settings.RoleSettingConfiguration(TenantId, RoleName, SettingName)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by RoleSettingRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_RoleSettingConfiguration_RoleSettingRowId
    ON settings.RoleSettingConfiguration(RoleSettingRowId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The RoleSetting configuration.',
    @level0type = N'SCHEMA', @level0name = N'settings',
    @level1type = N'TABLE',  @level1name = N'RoleSettingConfiguration';
GO
