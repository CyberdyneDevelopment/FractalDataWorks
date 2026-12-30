CREATE TABLE sec.ExternalIdentityProvisioner
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,[Name]              VARCHAR(200)      NOT NULL
        ,Domain              VARCHAR(100)      NOT NULL
        ,Implementation      VARCHAR(100)      NOT NULL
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
        ,CONSTRAINT PK_ExternalIdentityProvisioner PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_ExternalIdentityProvisioner_Id
    ON sec.ExternalIdentityProvisioner(Id);
GO

CREATE INDEX IX_ExternalIdentityProvisioner_IsCurrent
    ON sec.ExternalIdentityProvisioner(IsCurrent);
GO

CREATE INDEX IX_ExternalIdentityProvisioner_IsDeleted
    ON sec.ExternalIdentityProvisioner(IsDeleted);
GO

CREATE INDEX IX_ExternalIdentityProvisioner_Implementation
    ON sec.ExternalIdentityProvisioner(Implementation);
GO

CREATE UNIQUE INDEX UX_ExternalIdentityProvisioner_Id_Current
    ON sec.ExternalIdentityProvisioner(Id)
    WHERE IsCurrent = 1;
GO

CREATE UNIQUE INDEX UX_ExternalIdentityProvisioner_Name_Current
    ON sec.ExternalIdentityProvisioner([Name])
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_ExternalIdentityProvisioner_TenantId
    ON sec.ExternalIdentityProvisioner(TenantId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'External-identity first-login provisioning mechanism instances — a named, config-selected ServiceTypeCollection option (e.g. ClaimMapped) consulted by the token issuance path when a validated external identity has no existing auth.ExternalIdentity link. Parent header; the chosen Implementation''s policy lives on its typed body.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'ExternalIdentityProvisioner';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Version-specific surrogate primary key. Assigned by the database via IDENTITY.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'ExternalIdentityProvisioner',
    @level2type = N'COLUMN', @level2name = N'RowId';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Durable logical identity of this provisioner. Stable across versions; minted by the application before INSERT.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'ExternalIdentityProvisioner',
    @level2type = N'COLUMN', @level2name = N'Id';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Unique human-readable name for this provisioner instance.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'ExternalIdentityProvisioner',
    @level2type = N'COLUMN', @level2name = N'Name';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Discriminator for the typed body. Matches the TypeOption name registered in the ExternalIdentityProvisionerTypes ServiceTypeCollection (e.g. ClaimMapped).',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'ExternalIdentityProvisioner',
    @level2type = N'COLUMN', @level2name = N'Implementation';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Tenant this provisioner belongs to. NULL for global/system provisioners.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'ExternalIdentityProvisioner',
    @level2type = N'COLUMN', @level2name = N'TenantId';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Visibility group controlling which tenants or roles can read this provisioner. NULL for unrestricted within tenant.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'ExternalIdentityProvisioner',
    @level2type = N'COLUMN', @level2name = N'VisibilityGroupId';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'1 for the current (live) version of this provisioner record; 0 for superseded versions.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'ExternalIdentityProvisioner',
    @level2type = N'COLUMN', @level2name = N'IsCurrent';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Soft-delete flag. 1 means this provisioner has been deleted and should not be visible to the application.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'ExternalIdentityProvisioner',
    @level2type = N'COLUMN', @level2name = N'IsDeleted';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'CreateDate from the original source system, if migrated from an external store.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'ExternalIdentityProvisioner',
    @level2type = N'COLUMN', @level2name = N'SrcCreateDate';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Timestamp when this version record was inserted.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'ExternalIdentityProvisioner',
    @level2type = N'COLUMN', @level2name = N'CreateDate';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Database login that performed the INSERT.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'ExternalIdentityProvisioner',
    @level2type = N'COLUMN', @level2name = N'CreateBy';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Application user on whose behalf the INSERT was performed.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'ExternalIdentityProvisioner',
    @level2type = N'COLUMN', @level2name = N'CreateOnBehalfOf';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Timestamp of the most recent write to this record.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'ExternalIdentityProvisioner',
    @level2type = N'COLUMN', @level2name = N'ModifyDate';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Database login that performed the most recent write.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'ExternalIdentityProvisioner',
    @level2type = N'COLUMN', @level2name = N'ModifyBy';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Application user on whose behalf the most recent write was performed.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'ExternalIdentityProvisioner',
    @level2type = N'COLUMN', @level2name = N'ModifyOnBehalfOf';
GO
