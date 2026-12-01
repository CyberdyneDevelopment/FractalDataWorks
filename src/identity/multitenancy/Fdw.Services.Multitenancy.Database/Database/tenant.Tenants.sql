CREATE TABLE tenant.Tenants
    (
         RowId                   INT IDENTITY(1,1) NOT NULL
        ,Id                      UNIQUEIDENTIFIER   NOT NULL
        ,Slug                    VARCHAR(100)      NOT NULL
        ,OrgPrefix               VARCHAR(32)       NULL
        ,DisplayName             VARCHAR(200)      NOT NULL
        ,IsActive                BIT                NOT NULL DEFAULT 1
        ,IsGlobal                BIT                NOT NULL DEFAULT 0
        ,IsSelectable            BIT                NOT NULL
        ,ConnectionName          VARCHAR(256)      NULL
        ,ConfigurationSection    VARCHAR(256)      NULL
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
        ,DarkModeDefault         BIT                NOT NULL
        ,MaxUsers                INT                NULL
        ,StorageQuotaBytes       BIGINT             NULL
        ,ApiRateLimitPerMinute   INT                NULL
        ,CreatedAt               DATETIME2          NOT NULL DEFAULT (getutcdate())
        ,TenantId              UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId    UNIQUEIDENTIFIER   NULL
        ,IsCurrent               BIT                NOT NULL DEFAULT 1
        ,IsDeleted               BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate           DATETIMEOFFSET     NULL
        ,CreateDate              DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf        VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate              DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf        VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT PK_Tenants PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_Tenants_Id
    ON tenant.Tenants(Id);
GO

CREATE INDEX IX_Tenants_IsCurrent
    ON tenant.Tenants(IsCurrent);
GO

CREATE INDEX IX_Tenants_IsDeleted
    ON tenant.Tenants(IsDeleted);
GO

CREATE UNIQUE INDEX UX_Tenants_Id_Current
    ON tenant.Tenants(Id)
    WHERE IsCurrent = 1;
GO

CREATE UNIQUE INDEX UX_Tenants_Slug_Current
    ON tenant.Tenants(Slug)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

-- Why: Exactly one current, non-deleted tenant may be the global/home tenant.
CREATE UNIQUE INDEX UX_Tenants_IsGlobal_Current
    ON tenant.Tenants(IsGlobal)
    WHERE IsGlobal = 1 AND IsCurrent = 1 AND IsDeleted = 0;
GO

GO

-- Extended properties. Why they live here rather than in a separate script:
-- ConfigurationDb.ExtendedProperties.sql was excluded from the build (<Build Remove>), so every
-- property it held described the schema without ever reaching it. Beside the table, they deploy.
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Multi-tenant organization configuration with theme and quota settings. Implements FDW ITenant interface.', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'Tenants';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Surrogate primary key (auto-generated sequential GUID)', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'Tenants', @level2type=N'COLUMN', @level2name=N'RowId';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Unique tenant identifier', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'Tenants', @level2type=N'COLUMN', @level2name=N'Id';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'URL-friendly tenant identifier (e.g., acme-corp)', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'Tenants', @level2type=N'COLUMN', @level2name=N'Slug';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Human-readable tenant name', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'Tenants', @level2type=N'COLUMN', @level2name=N'DisplayName';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Whether tenant is active', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'Tenants', @level2type=N'COLUMN', @level2name=N'IsActive';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Whether a user can list or switch into this tenant. False for structural sentinel tenants (default, system) that exist for RLS/ownership purposes only, never as a place a user operates from.', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'Tenants', @level2type=N'COLUMN', @level2name=N'IsSelectable';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Name of the Connection config for tenant-specific data isolation', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'Tenants', @level2type=N'COLUMN', @level2name=N'ConnectionName';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Configuration section path for tenant settings', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'Tenants', @level2type=N'COLUMN', @level2name=N'ConfigurationSection';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Primary brand color (hex code)', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'Tenants', @level2type=N'COLUMN', @level2name=N'PrimaryColor';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Secondary brand color (hex code)', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'Tenants', @level2type=N'COLUMN', @level2name=N'SecondaryColor';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'URL to tenant logo image', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'Tenants', @level2type=N'COLUMN', @level2name=N'LogoUrl';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'URL to tenant favicon', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'Tenants', @level2type=N'COLUMN', @level2name=N'FaviconUrl';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'URL to custom CSS stylesheet', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'Tenants', @level2type=N'COLUMN', @level2name=N'CustomCssUrl';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Default UI theme mode (dark/light)', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'Tenants', @level2type=N'COLUMN', @level2name=N'DarkModeDefault';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Maximum allowed users for this tenant', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'Tenants', @level2type=N'COLUMN', @level2name=N'MaxUsers';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Storage quota in bytes', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'Tenants', @level2type=N'COLUMN', @level2name=N'StorageQuotaBytes';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'API rate limit requests per minute', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'Tenants', @level2type=N'COLUMN', @level2name=N'ApiRateLimitPerMinute';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'UTC timestamp when tenant was created', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'Tenants', @level2type=N'COLUMN', @level2name=N'CreatedAt';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Current version indicator (1=active, 0=superseded)', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'Tenants', @level2type=N'COLUMN', @level2name=N'IsCurrent';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Soft delete flag (1=deleted, 0=active)', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'Tenants', @level2type=N'COLUMN', @level2name=N'IsDeleted';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Original source system creation timestamp', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'Tenants', @level2type=N'COLUMN', @level2name=N'SrcCreateDate';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Record creation timestamp', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'Tenants', @level2type=N'COLUMN', @level2name=N'CreateDate';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Database principal who created the record', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'Tenants', @level2type=N'COLUMN', @level2name=N'CreateBy';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Application user who initiated the creation', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'Tenants', @level2type=N'COLUMN', @level2name=N'CreateOnBehalfOf';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Last modification timestamp', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'Tenants', @level2type=N'COLUMN', @level2name=N'ModifyDate';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Database principal who last modified the record', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'Tenants', @level2type=N'COLUMN', @level2name=N'ModifyBy';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Application user who initiated the modification', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'Tenants', @level2type=N'COLUMN', @level2name=N'ModifyOnBehalfOf';
GO
