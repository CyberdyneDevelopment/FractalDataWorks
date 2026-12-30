-- The ServerSetting implementation: the value a server setting holds, its data type and bounds.
-- Reached only through its domain row -- ServerSettingRowId is the foreign key to the domain row;
-- the implementation carries no Id of its own.
CREATE TABLE settings.ServerSettingConfiguration
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,ServerSettingRowId  INT                NOT NULL
        ,SettingValue        VARCHAR(MAX)      NOT NULL
        ,DataType            VARCHAR(64)       NOT NULL
        ,MinValue            VARCHAR(256)      NULL
        ,MaxValue            VARCHAR(256)      NULL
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
        ,CONSTRAINT FK_ServerSettingConfiguration_ServerSetting FOREIGN KEY (ServerSettingRowId) REFERENCES settings.ServerSetting(RowId)
        ,CONSTRAINT PK_ServerSettingConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_ServerSettingConfiguration_IsCurrent
    ON settings.ServerSettingConfiguration(IsCurrent);
GO

CREATE INDEX IX_ServerSettingConfiguration_IsDeleted
    ON settings.ServerSettingConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_ServerSettingConfiguration_ServerSettingRowId_Current
    ON settings.ServerSettingConfiguration(ServerSettingRowId)
    WHERE IsCurrent = 1;
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by ServerSettingRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_ServerSettingConfiguration_ServerSettingRowId
    ON settings.ServerSettingConfiguration(ServerSettingRowId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The ServerSetting implementation -- the value, data type and bounds of one server setting.',
    @level0type = N'SCHEMA', @level0name = N'settings',
    @level1type = N'TABLE',  @level1name = N'ServerSettingConfiguration';
GO
