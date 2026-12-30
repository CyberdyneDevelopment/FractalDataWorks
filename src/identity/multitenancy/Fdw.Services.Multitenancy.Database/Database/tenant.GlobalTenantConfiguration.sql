-- The Global tenant implementation (FDW-9986): the one home tenant: its members may act as any tenant, and a user may switch into it. What the implementation means is
-- the option's in code; this row holds the tenant's theme, connection and limits. Reached only through its domain row:
-- TenantsRowId is the foreign key to tenant.Tenants, and the row carries no Id of its own.
-- Why the same columns stand on each implementation's table: the runtime reads the implementation row alone.
-- Why TenantsRowId and not TenantRowId: the schema generator takes a key to a domain row only when it is called table + RowId.
CREATE TABLE tenant.GlobalTenantConfiguration
    (
         RowId                   INT IDENTITY(1,1) NOT NULL
        ,TenantsRowId            INT                NOT NULL
        ,OrgPrefix               VARCHAR(32)       NULL
        ,ConnectionName          VARCHAR(256)      NULL
        ,PrimaryColor            VARCHAR(20)       NOT NULL
        ,SecondaryColor          VARCHAR(20)       NOT NULL
        ,AccentColor             VARCHAR(20)       NOT NULL
        ,BackgroundColor         VARCHAR(20)       NOT NULL
        ,SurfaceColor            VARCHAR(20)       NOT NULL
        ,OverlayColor            VARCHAR(20)       NOT NULL
        ,SuccessColor            VARCHAR(20)       NOT NULL
        ,WarningColor            VARCHAR(20)       NOT NULL
        ,ErrorColor              VARCHAR(20)       NOT NULL
        ,InfoColor               VARCHAR(20)       NOT NULL
        ,TextMainColor           VARCHAR(20)       NOT NULL
        ,TextMutedColor          VARCHAR(20)       NOT NULL
        ,LogoUrl                 VARCHAR(500)      NULL
        ,FaviconUrl              VARCHAR(500)      NULL
        ,CustomCssUrl            VARCHAR(500)      NULL
        ,DarkModeDefault         BIT               NOT NULL
        ,MaxUsers                INT               NULL
        ,StorageQuotaBytes       BIGINT            NULL
        ,ApiRateLimitPerMinute   INT               NULL
        ,TenantId                UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId       UNIQUEIDENTIFIER   NULL
        ,IsCurrent               BIT                NOT NULL DEFAULT 1
        ,IsDeleted               BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate           DATETIMEOFFSET     NULL
        ,CreateDate              DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf        VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate              DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf        VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_GlobalTenantConfiguration_Tenants FOREIGN KEY (TenantsRowId) REFERENCES tenant.Tenants(RowId)
        ,CONSTRAINT PK_GlobalTenantConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_GlobalTenantConfiguration_IsCurrent
    ON tenant.GlobalTenantConfiguration(IsCurrent);
GO

CREATE INDEX IX_GlobalTenantConfiguration_IsDeleted
    ON tenant.GlobalTenantConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_GlobalTenantConfiguration_TenantsRowId_Current
    ON tenant.GlobalTenantConfiguration(TenantsRowId)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_GlobalTenantConfiguration_TenantId
    ON tenant.GlobalTenantConfiguration(TenantId);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by TenantsRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_GlobalTenantConfiguration_TenantsRowId
    ON tenant.GlobalTenantConfiguration(TenantsRowId);
GO

EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'A Global tenant: the one home tenant: its members may act as any tenant, and a user may switch into it.', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'GlobalTenantConfiguration';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'The version of the tenant this row belongs to (tenant.Tenants.RowId)', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'GlobalTenantConfiguration', @level2type=N'COLUMN', @level2name=N'TenantsRowId';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Prefix of the tenant''s permission policy names; NULL when it has none', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'GlobalTenantConfiguration', @level2type=N'COLUMN', @level2name=N'OrgPrefix';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Name of the connection the tenant''s own data lives on; NULL when it has none', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'GlobalTenantConfiguration', @level2type=N'COLUMN', @level2name=N'ConnectionName';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Primary brand color', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'GlobalTenantConfiguration', @level2type=N'COLUMN', @level2name=N'PrimaryColor';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Secondary brand color', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'GlobalTenantConfiguration', @level2type=N'COLUMN', @level2name=N'SecondaryColor';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Accent color', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'GlobalTenantConfiguration', @level2type=N'COLUMN', @level2name=N'AccentColor';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Page background color', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'GlobalTenantConfiguration', @level2type=N'COLUMN', @level2name=N'BackgroundColor';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Surface color', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'GlobalTenantConfiguration', @level2type=N'COLUMN', @level2name=N'SurfaceColor';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Overlay color', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'GlobalTenantConfiguration', @level2type=N'COLUMN', @level2name=N'OverlayColor';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Success color', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'GlobalTenantConfiguration', @level2type=N'COLUMN', @level2name=N'SuccessColor';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Warning color', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'GlobalTenantConfiguration', @level2type=N'COLUMN', @level2name=N'WarningColor';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Error color', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'GlobalTenantConfiguration', @level2type=N'COLUMN', @level2name=N'ErrorColor';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Information color', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'GlobalTenantConfiguration', @level2type=N'COLUMN', @level2name=N'InfoColor';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Main text color', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'GlobalTenantConfiguration', @level2type=N'COLUMN', @level2name=N'TextMainColor';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Muted text color', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'GlobalTenantConfiguration', @level2type=N'COLUMN', @level2name=N'TextMutedColor';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'URL of the tenant''s logo image', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'GlobalTenantConfiguration', @level2type=N'COLUMN', @level2name=N'LogoUrl';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'URL of the tenant''s favicon', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'GlobalTenantConfiguration', @level2type=N'COLUMN', @level2name=N'FaviconUrl';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'URL of the tenant''s own stylesheet', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'GlobalTenantConfiguration', @level2type=N'COLUMN', @level2name=N'CustomCssUrl';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Whether the dark theme is the tenant''s default', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'GlobalTenantConfiguration', @level2type=N'COLUMN', @level2name=N'DarkModeDefault';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Most users the tenant may have; NULL is no limit', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'GlobalTenantConfiguration', @level2type=N'COLUMN', @level2name=N'MaxUsers';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Storage quota in bytes; NULL is no limit', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'GlobalTenantConfiguration', @level2type=N'COLUMN', @level2name=N'StorageQuotaBytes';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'API requests allowed per minute; NULL is no limit', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'GlobalTenantConfiguration', @level2type=N'COLUMN', @level2name=N'ApiRateLimitPerMinute';
GO
