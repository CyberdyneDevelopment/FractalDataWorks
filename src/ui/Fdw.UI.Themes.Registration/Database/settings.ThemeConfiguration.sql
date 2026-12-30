-- The Theme implementation: everything a Theme carries. Reached only through its domain row --
-- ThemeRowId is the foreign key to the domain row; the implementation carries no Id of its own.
CREATE TABLE settings.ThemeConfiguration
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,ThemeRowId       INT                NOT NULL
        ,DisplayName      VARCHAR(200)      NULL
        ,PrimaryColor     VARCHAR(50)       NOT NULL
        ,SecondaryColor   VARCHAR(50)       NOT NULL
        ,TertiaryColor    VARCHAR(50)       NULL
        ,BackgroundColor  VARCHAR(50)       NOT NULL
        ,SurfaceColor     VARCHAR(50)       NOT NULL
        ,ErrorColor       VARCHAR(50)       NOT NULL
        ,WarningColor     VARCHAR(50)       NOT NULL
        ,SuccessColor     VARCHAR(50)       NOT NULL
        ,InfoColor        VARCHAR(50)       NOT NULL
        ,TextPrimary      VARCHAR(50)       NOT NULL
        ,TextSecondary    VARCHAR(50)       NOT NULL
        ,TextDisabled     VARCHAR(50)       NULL
        ,TextOnPrimary    VARCHAR(50)       NULL
        ,TextOnSecondary  VARCHAR(50)       NULL
        ,FontFamily       VARCHAR(200)      NOT NULL
        ,FontFamilyMono   VARCHAR(200)      NOT NULL
        ,FontSizeBase     INT                NOT NULL
        ,BorderRadius     INT                NOT NULL
        ,IsDarkMode       BIT                NOT NULL
        ,IsDefault        BIT                NOT NULL
        ,IsBuiltIn        BIT                NOT NULL
        ,LogoUrl          VARCHAR(500)      NULL
        ,AppName          VARCHAR(200)      NOT NULL
        ,FaviconUrl       VARCHAR(500)      NULL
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
        ,CONSTRAINT FK_ThemeConfiguration_Theme FOREIGN KEY (ThemeRowId) REFERENCES settings.Theme(RowId)
        ,CONSTRAINT PK_ThemeConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_ThemeConfiguration_IsCurrent
    ON settings.ThemeConfiguration(IsCurrent);
GO

CREATE INDEX IX_ThemeConfiguration_IsDeleted
    ON settings.ThemeConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_ThemeConfiguration_ThemeRowId_Current
    ON settings.ThemeConfiguration(ThemeRowId)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_ThemeConfiguration_TenantId
    ON settings.ThemeConfiguration(TenantId)
    WHERE TenantId IS NOT NULL;
GO

CREATE UNIQUE INDEX UX_ThemeConfiguration_IsDefault_Current
    ON settings.ThemeConfiguration(IsDefault)
    WHERE IsCurrent = 1 AND IsDeleted = 0 AND IsDefault = 1;
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by ThemeRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_ThemeConfiguration_ThemeRowId
    ON settings.ThemeConfiguration(ThemeRowId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The Theme configuration.',
    @level0type = N'SCHEMA', @level0name = N'settings',
    @level1type = N'TABLE',  @level1name = N'ThemeConfiguration';
GO
