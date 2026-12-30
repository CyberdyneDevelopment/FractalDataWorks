-- The UserPreferences implementation: everything a UserPreferences carries. Reached only through its domain row --
-- UserPreferencesRowId is the foreign key to the domain row; the implementation carries no Id of its own.
CREATE TABLE usr.UserPreferencesConfiguration
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,UserPreferencesRowId  INT                NOT NULL
        ,UserId                UNIQUEIDENTIFIER   NOT NULL
        ,ThemeName             VARCHAR(100)      NULL
        ,DarkMode              BIT                NOT NULL DEFAULT 0
        ,ColorMode             VARCHAR(10)       NULL
        ,Language              VARCHAR(20)       NULL
        ,Timezone              VARCHAR(100)      NULL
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
        ,CONSTRAINT FK_UserPreferencesConfiguration_UserPreferences FOREIGN KEY (UserPreferencesRowId) REFERENCES usr.UserPreferences(RowId)
        ,CONSTRAINT PK_UserPreferencesConfiguration PRIMARY KEY CLUSTERED (RowId)
        ,CONSTRAINT CK_UserPreferencesConfiguration_ColorMode CHECK (ColorMode IN ('light', 'dark', 'system'))
    );
GO

-- FDW-9487: the configuration providers read this table by Id under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_UserPreferencesConfiguration_Id
    ON usr.UserPreferencesConfiguration(Id);
GO

CREATE INDEX IX_UserPreferencesConfiguration_IsCurrent
    ON usr.UserPreferencesConfiguration(IsCurrent);
GO

CREATE INDEX IX_UserPreferencesConfiguration_IsDeleted
    ON usr.UserPreferencesConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_UserPreferencesConfiguration_UserPreferencesRowId_Current
    ON usr.UserPreferencesConfiguration(UserPreferencesRowId)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_UserPreferencesConfiguration_UserId
    ON usr.UserPreferencesConfiguration(UserId);
GO

CREATE UNIQUE INDEX UX_UserPreferencesConfiguration_UserId_Current
    ON usr.UserPreferencesConfiguration(UserId)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by UserPreferencesRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_UserPreferencesConfiguration_UserPreferencesRowId
    ON usr.UserPreferencesConfiguration(UserPreferencesRowId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The UserPreferences configuration.',
    @level0type = N'SCHEMA', @level0name = N'usr',
    @level1type = N'TABLE',  @level1name = N'UserPreferencesConfiguration';
GO
