-- The ExternalIdentityProvisionerBinding implementation: everything a ExternalIdentityProvisionerBinding carries. Reached only through its domain row --
-- ExternalIdentityProvisionerBindingRowId is the foreign key to the domain row; the implementation carries no Id of its own.
CREATE TABLE sec.ExternalIdentityProvisionerBindingConfiguration
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,ExternalIdentityProvisionerBindingRowId  INT                NOT NULL
        ,ProviderName                             VARCHAR(200)      NOT NULL
        ,ProvisionerName                          VARCHAR(200)      NOT NULL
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
        ,CONSTRAINT FK_ExternalIdentityProvisionerBindingConfiguration_ExternalIdentityProvisionerBinding FOREIGN KEY (ExternalIdentityProvisionerBindingRowId) REFERENCES sec.ExternalIdentityProvisionerBinding(RowId)
        ,CONSTRAINT PK_ExternalIdentityProvisionerBindingConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_ExternalIdentityProvisionerBindingConfiguration_IsCurrent
    ON sec.ExternalIdentityProvisionerBindingConfiguration(IsCurrent);
GO

CREATE INDEX IX_ExternalIdentityProvisionerBindingConfiguration_IsDeleted
    ON sec.ExternalIdentityProvisionerBindingConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_ExternalIdentityProvisionerBindingConfiguration_ExternalIdentityProvisionerBindingRowId_Current
    ON sec.ExternalIdentityProvisionerBindingConfiguration(ExternalIdentityProvisionerBindingRowId)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_ExternalIdentityProvisionerBindingConfiguration_ProviderName
    ON sec.ExternalIdentityProvisionerBindingConfiguration(ProviderName);
GO

CREATE INDEX IX_ExternalIdentityProvisionerBindingConfiguration_ProvisionerName
    ON sec.ExternalIdentityProvisionerBindingConfiguration(ProvisionerName);
GO

CREATE UNIQUE INDEX UX_ExternalIdentityProvisionerBindingConfiguration_TenantId_ProviderName_Current
    ON sec.ExternalIdentityProvisionerBindingConfiguration(TenantId, ProviderName)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_ExternalIdentityProvisionerBindingConfiguration_TenantId
    ON sec.ExternalIdentityProvisionerBindingConfiguration(TenantId);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by ExternalIdentityProvisionerBindingRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_ExternalIdentityProvisionerBindingConfiguration_ExternalIdentityProvisionerBindingRowId
    ON sec.ExternalIdentityProvisionerBindingConfiguration(ExternalIdentityProvisionerBindingRowId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'Flat selector binding a (TenantId, ProviderName) pair to the named sec.ExternalIdentityProvisioner that should handle first-login provisioning for that provider, for that tenant (NULL TenantId = the global/system binding). Exact-match only — there is no tenant-to-global fall-through; absence of a matching row means provisioning stays default-OFF for that provider.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'ExternalIdentityProvisionerBindingConfiguration';
GO
