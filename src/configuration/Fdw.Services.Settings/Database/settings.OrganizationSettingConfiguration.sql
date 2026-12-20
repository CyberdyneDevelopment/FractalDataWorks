-- The OrganizationSetting implementation: everything a OrganizationSetting carries. Reached only through its domain row --
-- OrganizationSettingRowId is the foreign key to the domain row; the implementation carries no Id of its own.
CREATE TABLE settings.OrganizationSettingConfiguration
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,OrganizationSettingRowId  INT                NOT NULL
        ,OrganizationId      UNIQUEIDENTIFIER   NOT NULL
        ,SettingName         VARCHAR(256)      NOT NULL
        ,SettingValue        VARCHAR(MAX)      NOT NULL
        ,IsActive            BIT                NOT NULL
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
        ,CONSTRAINT FK_OrganizationSettingConfiguration_OrganizationSetting FOREIGN KEY (OrganizationSettingRowId) REFERENCES settings.OrganizationSetting(RowId)
        ,CONSTRAINT PK_OrganizationSettingConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by Id under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_OrganizationSettingConfiguration_Id
    ON settings.OrganizationSettingConfiguration(Id);
GO

CREATE INDEX IX_OrganizationSettingConfiguration_IsCurrent
    ON settings.OrganizationSettingConfiguration(IsCurrent);
GO

CREATE INDEX IX_OrganizationSettingConfiguration_IsDeleted
    ON settings.OrganizationSettingConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_OrganizationSettingConfiguration_OrganizationSettingRowId_Current
    ON settings.OrganizationSettingConfiguration(OrganizationSettingRowId)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_OrganizationSettingConfiguration_TenantId
    ON settings.OrganizationSettingConfiguration(TenantId);
GO

CREATE INDEX IX_OrganizationSettingConfiguration_OrganizationId
    ON settings.OrganizationSettingConfiguration(OrganizationId);
GO

CREATE INDEX IX_OrganizationSettingConfiguration_SettingName
    ON settings.OrganizationSettingConfiguration(SettingName);
GO

CREATE UNIQUE INDEX UX_OrganizationSettingConfiguration_OrganizationId_SettingName_Current
    ON settings.OrganizationSettingConfiguration(OrganizationId, SettingName)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by OrganizationSettingRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_OrganizationSettingConfiguration_OrganizationSettingRowId
    ON settings.OrganizationSettingConfiguration(OrganizationSettingRowId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The OrganizationSetting configuration.',
    @level0type = N'SCHEMA', @level0name = N'settings',
    @level1type = N'TABLE',  @level1name = N'OrganizationSettingConfiguration';
GO
