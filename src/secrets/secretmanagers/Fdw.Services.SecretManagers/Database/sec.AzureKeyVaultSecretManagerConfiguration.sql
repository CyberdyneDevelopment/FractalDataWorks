CREATE TABLE sec.AzureKeyVaultSecretManagerConfiguration
    (
         RowId                     INT IDENTITY(1,1) NOT NULL
        ,Id                        UNIQUEIDENTIFIER   NOT NULL
        ,SecretManagerRowId        INT   NOT NULL
        ,IsEnabled                 BIT                NOT NULL
        ,VaultUri                  VARCHAR(500)      NULL
        ,AuthenticationMethod      VARCHAR(50)       NULL
        ,AzureTenantId             VARCHAR(256)      NULL
        ,ClientId                  VARCHAR(256)      NULL
        ,ClientSecret              VARCHAR(500)      NULL
        ,CertificatePath           VARCHAR(500)      NULL
        ,CertificatePassword       VARCHAR(500)      NULL
        ,Timeout                   BIGINT             NULL
        ,EnableTracing             BIT                NOT NULL
        ,ValidateOnStartup         BIT                NOT NULL
        ,MaxSecretsPerPage         INT                NULL
        ,IncludeDeletedByDefault   BIT                NOT NULL
        ,ManagedIdentityId         VARCHAR(256)      NULL
        ,TenantId              UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId    UNIQUEIDENTIFIER   NULL
        ,IsCurrent                 BIT                NOT NULL DEFAULT 1
        ,IsDeleted                 BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate             DATETIMEOFFSET     NULL
        ,CreateDate                DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                  VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf          VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate                DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                  VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf          VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        -- FDW-8561: the client secret is read from this secret manager, under this key. The two columns come last, so the publish adds them
        -- in place and does not rebuild the table. ClientSecret and CertificatePassword above are kept for 1.8 only, so a stated value is refused.
        ,ClientSecretManagerName   VARCHAR(256)      NULL
        ,ClientSecretKeyName       VARCHAR(256)      NULL
        ,CONSTRAINT FK_AzureKeyVaultSecretManagerConfiguration_SecretManager FOREIGN KEY (SecretManagerRowId) REFERENCES sec.SecretManager(RowId)
        ,CONSTRAINT PK_AzureKeyVaultSecretManagerConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by Id under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_AzureKeyVaultSecretManagerConfiguration_Id
    ON sec.AzureKeyVaultSecretManagerConfiguration(Id);
GO

CREATE INDEX IX_AzureKeyVaultSecretManagerConfiguration_IsCurrent
    ON sec.AzureKeyVaultSecretManagerConfiguration(IsCurrent);
GO

CREATE INDEX IX_AzureKeyVaultSecretManagerConfiguration_IsDeleted
    ON sec.AzureKeyVaultSecretManagerConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_AzureKeyVaultSecretManagerConfiguration_SecretManagerRowId_Current
    ON sec.AzureKeyVaultSecretManagerConfiguration(SecretManagerRowId)
    WHERE IsCurrent = 1;
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by SecretManagerRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_AzureKeyVaultSecretManagerConfiguration_SecretManagerRowId
    ON sec.AzureKeyVaultSecretManagerConfiguration(SecretManagerRowId);
GO
