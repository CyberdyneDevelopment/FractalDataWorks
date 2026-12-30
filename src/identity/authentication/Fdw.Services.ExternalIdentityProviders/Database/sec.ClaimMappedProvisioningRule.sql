CREATE TABLE sec.ClaimMappedProvisioningRule
    (
         RowId                                       INT IDENTITY(1,1) NOT NULL
        ,Id                                          UNIQUEIDENTIFIER   NOT NULL
        -- ClaimMappedProvisioningRuleConfiguration.Name: what the provisioner's logs call the rule
        -- that provisioned an account.
        ,[Name]                                      VARCHAR(200)      NOT NULL
        ,ClaimMappedExternalIdentityProvisionerConfigurationRowId INT                NOT NULL
        ,ClaimType                                   VARCHAR(200)      NOT NULL
        ,ClaimValue                                  VARCHAR(200)      NOT NULL
        ,Roles                                       VARCHAR(1000)     NOT NULL
        ,UsernameClaimType                           VARCHAR(200)      NOT NULL
        ,EmailClaimType                              VARCHAR(200)      NULL
        -- Why NOT NULL, no default, and only ONE TenantId column (unlike every sibling table, which
        -- carries a nullable row-visibility TenantId): this column IS
        -- ClaimMappedProvisioningRuleConfiguration.TenantId — the tenant a matched account is
        -- provisioned INTO, not row ownership. UserConfigurationProvider.CreateUser takes a
        -- non-nullable tenant, and which tenant an auto-provisioned account belongs to is the
        -- deployment's decision to make per rule, never assumed (inventing one — a "global" sentinel
        -- Guid, say — is exactly the fallback the no-fallbacks rule exists to catch). The column name
        -- must stay exactly "TenantId" to match the mapped property; do not rename it to something
        -- like ProvisioningTenantId without also renaming the C# property.
        ,TenantId                                    UNIQUEIDENTIFIER   NOT NULL
        -- ClaimMappedProvisioningRuleConfiguration.GrantTenantAccess: whether a matched account also
        -- gets its DEFAULT membership in TenantId (a tenant.UserTenants row). A login lands in the
        -- user's default membership and is refused without one (UserTenantResolver, FDW-825), so a
        -- rule that does not grant it provisions an account that can never sign in. NOT NULL with no
        -- default: each rule states it.
        ,GrantTenantAccess                           BIT                NOT NULL
        ,ExecutionOrder                              INT                NOT NULL
        ,VisibilityGroupId                           UNIQUEIDENTIFIER   NULL
        ,IsCurrent                                   BIT                NOT NULL DEFAULT 1
        ,IsDeleted                                   BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate                               DATETIMEOFFSET     NULL
        ,CreateDate                                  DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                                    VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf                            VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate                                  DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                                    VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf                            VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_ClaimMappedProvisioningRule_ClaimMappedExternalIdentityProvisionerConfiguration FOREIGN KEY (ClaimMappedExternalIdentityProvisionerConfigurationRowId) REFERENCES sec.ClaimMappedExternalIdentityProvisionerConfiguration(RowId)
        ,CONSTRAINT PK_ClaimMappedProvisioningRule PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_ClaimMappedProvisioningRule_ClaimMappedExternalIdentityProvisionerConfigurationRowId
    ON sec.ClaimMappedProvisioningRule(ClaimMappedExternalIdentityProvisionerConfigurationRowId);
GO

CREATE INDEX IX_ClaimMappedProvisioningRule_IsCurrent
    ON sec.ClaimMappedProvisioningRule(IsCurrent);
GO

CREATE INDEX IX_ClaimMappedProvisioningRule_IsDeleted
    ON sec.ClaimMappedProvisioningRule(IsDeleted);
GO

CREATE UNIQUE INDEX UX_ClaimMappedProvisioningRule_Id
    ON sec.ClaimMappedProvisioningRule(Id);
GO

CREATE UNIQUE INDEX UX_ClaimMappedProvisioningRule_ClaimMapped_ExecutionOrder_Current
    ON sec.ClaimMappedProvisioningRule(ClaimMappedExternalIdentityProvisionerConfigurationRowId, ExecutionOrder)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_ClaimMappedProvisioningRule_TenantId
    ON sec.ClaimMappedProvisioningRule(TenantId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Ordered child of sec.ClaimMappedExternalIdentityProvisionerConfiguration — one matchable rule per row: a claim to look for on the presented subject, and what account/role to create when it matches. ClaimMappedProvisioner sorts these by ExecutionOrder ascending in memory (the read cascade does not order children); the first matching rule wins. Every value a match/provisioning decision depends on lives on this row — no claim type, claim value, role name, or username/email claim source is a literal in application code.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'ClaimMappedProvisioningRule';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Version-specific surrogate primary key. Assigned by the database via IDENTITY.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'ClaimMappedProvisioningRule',
    @level2type = N'COLUMN', @level2name = N'RowId';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Durable logical identity of this rule. Stable across versions; minted by the application before INSERT.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'ClaimMappedProvisioningRule',
    @level2type = N'COLUMN', @level2name = N'Id';
GO

GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Foreign key to the owning sec.ClaimMappedExternalIdentityProvisionerConfiguration(RowId). Version-on-write: joins on the specific owner version that was current when this rule was written.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'ClaimMappedProvisioningRule',
    @level2type = N'COLUMN', @level2name = N'ClaimMappedExternalIdentityProvisionerConfigurationRowId';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Claim type this rule matches on the presented subject (e.g. a custom "AutoAdmin" claim).',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'ClaimMappedProvisioningRule',
    @level2type = N'COLUMN', @level2name = N'ClaimType';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Claim value this rule requires, matched ordinally against ClaimType.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'ClaimMappedProvisioningRule',
    @level2type = N'COLUMN', @level2name = N'ClaimValue';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'FDW role names granted when this rule matches, comma separated. Mirrors JwtBearerAuthenticationConfiguration.Roles: these expand to permissions through authz.RolePermission, the same expansion a signed-in user''s roles go through.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'ClaimMappedProvisioningRule',
    @level2type = N'COLUMN', @level2name = N'Roles';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Claim type read for the new account''s username. Required with no default: inventing a username from the subject identifier when unset would be a choice the deployment never made.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'ClaimMappedProvisioningRule',
    @level2type = N'COLUMN', @level2name = N'UsernameClaimType';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Claim type read for the new account''s email, or NULL if this rule''s accounts carry no email.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'ClaimMappedProvisioningRule',
    @level2type = N'COLUMN', @level2name = N'EmailClaimType';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Tenant a matched account is created IN — NOT the standard row-visibility TenantId every sibling table carries (this table has no separate one). Required with no default: UserConfigurationProvider.CreateUser takes a non-nullable tenant, and which tenant an auto-provisioned account belongs to is the deployment''s decision to make per rule, never assumed.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'ClaimMappedProvisioningRule',
    @level2type = N'COLUMN', @level2name = N'TenantId';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Ascending order in which this rule is tried within its owning provisioner. The first matching rule wins. Unique per (ClaimMappedExternalIdentityProvisionerConfigurationRowId, ExecutionOrder) among current, non-deleted rows.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'ClaimMappedProvisioningRule',
    @level2type = N'COLUMN', @level2name = N'ExecutionOrder';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Visibility group controlling which tenants or roles can read this rule.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'ClaimMappedProvisioningRule',
    @level2type = N'COLUMN', @level2name = N'VisibilityGroupId';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'1 for the current (live) version of this rule; 0 for superseded versions.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'ClaimMappedProvisioningRule',
    @level2type = N'COLUMN', @level2name = N'IsCurrent';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Soft-delete flag. 1 means this rule has been deleted.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'ClaimMappedProvisioningRule',
    @level2type = N'COLUMN', @level2name = N'IsDeleted';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'CreateDate from the original source system, if migrated.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'ClaimMappedProvisioningRule',
    @level2type = N'COLUMN', @level2name = N'SrcCreateDate';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Timestamp when this version record was inserted.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'ClaimMappedProvisioningRule',
    @level2type = N'COLUMN', @level2name = N'CreateDate';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Database login that performed the INSERT.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'ClaimMappedProvisioningRule',
    @level2type = N'COLUMN', @level2name = N'CreateBy';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Application user on whose behalf the INSERT was performed.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'ClaimMappedProvisioningRule',
    @level2type = N'COLUMN', @level2name = N'CreateOnBehalfOf';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Timestamp of the most recent write to this record.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'ClaimMappedProvisioningRule',
    @level2type = N'COLUMN', @level2name = N'ModifyDate';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Database login that performed the most recent write.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'ClaimMappedProvisioningRule',
    @level2type = N'COLUMN', @level2name = N'ModifyBy';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Application user on whose behalf the most recent write was performed.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'ClaimMappedProvisioningRule',
    @level2type = N'COLUMN', @level2name = N'ModifyOnBehalfOf';
GO
