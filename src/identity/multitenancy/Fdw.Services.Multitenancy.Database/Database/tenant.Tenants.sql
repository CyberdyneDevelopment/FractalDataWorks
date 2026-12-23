-- The Tenant domain (FDW-9986): Id, Name, Domain and Implementation, plus what a list of tenants shows (its slug and whether it is active).
-- The implementation says what the tenant is: Global (the one home tenant), Normal (a tenant a user may switch into) or System (a platform
-- tenant no user switches into). Its theme, connection and limits are on tenant.<Implementation>TenantConfiguration, reached through this row.
CREATE TABLE tenant.Tenants
    (
         RowId                   INT IDENTITY(1,1) NOT NULL
        ,Id                      UNIQUEIDENTIFIER   NOT NULL
        ,Slug                    VARCHAR(100)      NOT NULL
        ,IsActive                BIT                NOT NULL DEFAULT 1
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
        -- FDW-9986: last in the table, where the in-place migration puts them.
        ,[Name]                  VARCHAR(200)      NOT NULL
        ,Domain                  VARCHAR(100)      NOT NULL
        ,Implementation          VARCHAR(100)      NOT NULL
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

-- FDW-9986: a tenant is found by its name or its slug, so no two current tenants share a name.
CREATE UNIQUE INDEX UX_Tenants_Name_Current
    ON tenant.Tenants([Name])
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

-- Why: Exactly one current, non-deleted tenant may be the global/home tenant: the one whose implementation is Global.
CREATE UNIQUE INDEX UX_Tenants_Global_Current
    ON tenant.Tenants(Implementation)
    WHERE Implementation = 'Global' AND IsCurrent = 1 AND IsDeleted = 0;
GO

-- Extended properties. Why they live here rather than in a separate script:
-- ConfigurationDb.ExtendedProperties.sql was excluded from the build (<Build Remove>), so every
-- property it held described the schema without ever reaching it. Beside the table, they deploy.
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'The tenants: identity, slug, state and which implementation each one is.', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'Tenants';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Surrogate primary key (auto-generated sequential GUID)', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'Tenants', @level2type=N'COLUMN', @level2name=N'RowId';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Unique tenant identifier', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'Tenants', @level2type=N'COLUMN', @level2name=N'Id';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Human-readable tenant name, unique among current tenants', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'Tenants', @level2type=N'COLUMN', @level2name=N'Name';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'The service domain: Tenant', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'Tenants', @level2type=N'COLUMN', @level2name=N'Domain';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Which tenant implementation this is: Global, Normal or System', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'Tenants', @level2type=N'COLUMN', @level2name=N'Implementation';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'URL-friendly tenant identifier (e.g., acme-corp)', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'Tenants', @level2type=N'COLUMN', @level2name=N'Slug';
GO
EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Whether tenant is active', @level0type=N'SCHEMA', @level0name=N'tenant', @level1type=N'TABLE', @level1name=N'Tenants', @level2type=N'COLUMN', @level2name=N'IsActive';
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
