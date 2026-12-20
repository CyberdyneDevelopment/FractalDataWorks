-- The TenantSetting implementation: everything a TenantSetting carries. Reached only through its domain row --
-- TenantSettingRowId is the foreign key to the domain row; the implementation carries no Id of its own.
CREATE TABLE settings.TenantSettingConfiguration
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,TenantSettingRowId  INT                NOT NULL
        ,SettingName         VARCHAR(256)      NOT NULL
        ,SettingValue        VARCHAR(MAX)      NOT NULL
        ,IsActive            BIT                NOT NULL
        ,IsLocked            BIT                NOT NULL DEFAULT 0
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
        ,CONSTRAINT FK_TenantSettingConfiguration_TenantSetting FOREIGN KEY (TenantSettingRowId) REFERENCES settings.TenantSetting(RowId)
        ,CONSTRAINT PK_TenantSettingConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by Id under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_TenantSettingConfiguration_Id
    ON settings.TenantSettingConfiguration(Id);
GO

CREATE INDEX IX_TenantSettingConfiguration_IsCurrent
    ON settings.TenantSettingConfiguration(IsCurrent);
GO

CREATE INDEX IX_TenantSettingConfiguration_IsDeleted
    ON settings.TenantSettingConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_TenantSettingConfiguration_TenantSettingRowId_Current
    ON settings.TenantSettingConfiguration(TenantSettingRowId)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_TenantSettingConfiguration_TenantId
    ON settings.TenantSettingConfiguration(TenantId);
GO

CREATE INDEX IX_TenantSettingConfiguration_SettingName
    ON settings.TenantSettingConfiguration(SettingName);
GO

CREATE UNIQUE INDEX UX_TenantSettingConfiguration_TenantId_SettingName_Current
    ON settings.TenantSettingConfiguration(TenantId, SettingName)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by TenantSettingRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_TenantSettingConfiguration_TenantSettingRowId
    ON settings.TenantSettingConfiguration(TenantSettingRowId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The TenantSetting configuration.',
    @level0type = N'SCHEMA', @level0name = N'settings',
    @level1type = N'TABLE',  @level1name = N'TenantSettingConfiguration';
GO
