CREATE TABLE sec.ClaimMappedExternalIdentityProvisionerConfiguration
    (
         RowId                            INT IDENTITY(1,1) NOT NULL
        ,ExternalIdentityProvisionerRowId INT                NOT NULL
        ,TenantId                         UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId                UNIQUEIDENTIFIER   NULL
        ,IsCurrent                        BIT                NOT NULL DEFAULT 1
        ,IsDeleted                        BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate                    DATETIMEOFFSET     NULL
        ,CreateDate                       DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                         VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf                 VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate                       DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                         VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf                 VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_ClaimMappedExternalIdentityProvisionerConfiguration_ExternalIdentityProvisioner FOREIGN KEY (ExternalIdentityProvisionerRowId) REFERENCES sec.ExternalIdentityProvisioner(RowId)
        ,CONSTRAINT PK_ClaimMappedExternalIdentityProvisionerConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_ClaimMappedExternalIdentityProvisionerConfiguration_IsCurrent
    ON sec.ClaimMappedExternalIdentityProvisionerConfiguration(IsCurrent);
GO

CREATE INDEX IX_ClaimMappedExternalIdentityProvisionerConfiguration_IsDeleted
    ON sec.ClaimMappedExternalIdentityProvisionerConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_ClaimMappedExternalIdentityProvisionerConfiguration_ExternalIdentityProvisionerRowId_Current
    ON sec.ClaimMappedExternalIdentityProvisionerConfiguration(ExternalIdentityProvisionerRowId)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_ClaimMappedExternalIdentityProvisionerConfiguration_TenantId
    ON sec.ClaimMappedExternalIdentityProvisionerConfiguration(TenantId);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by ExternalIdentityProvisionerRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_ClaimMappedExternalIdentityProvisionerConfiguration_ExternalIdentityProvisionerRowId
    ON sec.ClaimMappedExternalIdentityProvisionerConfiguration(ExternalIdentityProvisionerRowId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'The ClaimMapped implementation of the ExternalIdentityProvisioner domain — a leaf provisioner that JIT-creates a local account (and grants configured roles) the first time a federated subject presents a claim matching one of its ordered sec.ClaimMappedProvisioningRule children. Carries no scalar policy of its own; every claim type, claim value, role name, and username/email claim source is configuration on the child rows, never a literal in code.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'ClaimMappedExternalIdentityProvisionerConfiguration';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Version-specific surrogate primary key. Assigned by the database via IDENTITY.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'ClaimMappedExternalIdentityProvisionerConfiguration',
    @level2type = N'COLUMN', @level2name = N'RowId';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Foreign key to the parent sec.ExternalIdentityProvisioner(RowId). Version-on-write: joins on the specific parent version that was current when this typed body was written.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'ClaimMappedExternalIdentityProvisionerConfiguration',
    @level2type = N'COLUMN', @level2name = N'ExternalIdentityProvisionerRowId';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Tenant this typed body belongs to. NULL for global/system provisioners.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'ClaimMappedExternalIdentityProvisionerConfiguration',
    @level2type = N'COLUMN', @level2name = N'TenantId';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Visibility group controlling which tenants or roles can read this record.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'ClaimMappedExternalIdentityProvisionerConfiguration',
    @level2type = N'COLUMN', @level2name = N'VisibilityGroupId';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'1 for the current (live) version; 0 for superseded versions.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'ClaimMappedExternalIdentityProvisionerConfiguration',
    @level2type = N'COLUMN', @level2name = N'IsCurrent';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Soft-delete flag. 1 means this record has been deleted.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'ClaimMappedExternalIdentityProvisionerConfiguration',
    @level2type = N'COLUMN', @level2name = N'IsDeleted';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'CreateDate from the original source system, if migrated.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'ClaimMappedExternalIdentityProvisionerConfiguration',
    @level2type = N'COLUMN', @level2name = N'SrcCreateDate';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Timestamp when this version record was inserted.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'ClaimMappedExternalIdentityProvisionerConfiguration',
    @level2type = N'COLUMN', @level2name = N'CreateDate';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Database login that performed the INSERT.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'ClaimMappedExternalIdentityProvisionerConfiguration',
    @level2type = N'COLUMN', @level2name = N'CreateBy';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Application user on whose behalf the INSERT was performed.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'ClaimMappedExternalIdentityProvisionerConfiguration',
    @level2type = N'COLUMN', @level2name = N'CreateOnBehalfOf';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Timestamp of the most recent write to this record.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'ClaimMappedExternalIdentityProvisionerConfiguration',
    @level2type = N'COLUMN', @level2name = N'ModifyDate';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Database login that performed the most recent write.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'ClaimMappedExternalIdentityProvisionerConfiguration',
    @level2type = N'COLUMN', @level2name = N'ModifyBy';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Application user on whose behalf the most recent write was performed.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'ClaimMappedExternalIdentityProvisionerConfiguration',
    @level2type = N'COLUMN', @level2name = N'ModifyOnBehalfOf';
GO
