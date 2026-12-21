-- Typed body for the HashiCorp Vault secret manager.
-- Why there is no token or secret-id column: this manager's OWN login credential is resolved through
-- another secret manager (AuthSecretManagerName/AuthSecretKeyName), or is a workload assertion read
-- at login time (AuthAssertionLocation). Storing a Vault credential here would put the key to every
-- secret in the same database the secrets were moved out of.
CREATE TABLE sec.HashiCorpVaultSecretManagerConfiguration
    (
         RowId                  INT IDENTITY(1,1) NOT NULL
        ,Id                     UNIQUEIDENTIFIER   NOT NULL
        ,SecretManagerRowId     INT                NOT NULL
        ,[Address]              VARCHAR(500)      NOT NULL
        ,VaultNamespace         VARCHAR(256)      NULL
        -- Engine decides what a read MEANS: KeyValue returns a stored secret, Database has Vault
        -- issue a fresh lease-bound credential.
        ,Engine                 VARCHAR(100)      NOT NULL
        ,Mount                  VARCHAR(256)      NOT NULL
        ,AuthMethod             VARCHAR(100)      NOT NULL
        ,AuthMount              VARCHAR(256)      NULL
        ,AuthRoleId             VARCHAR(256)      NULL
        ,AuthSecretManagerName  VARCHAR(256)      NULL
        ,AuthSecretKeyName      VARCHAR(256)      NULL
        ,AuthAssertionLocation  VARCHAR(500)      NULL
        ,TenantId               UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId      UNIQUEIDENTIFIER   NULL
        ,IsCurrent              BIT                NOT NULL DEFAULT 1
        ,IsDeleted              BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate          DATETIMEOFFSET     NULL
        ,CreateDate             DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy               VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf       VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate             DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy               VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf       VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        -- FDW-8562: how many seconds a call to Vault may take. NULL: the default the HashiCorp Vault type declares, which a host can change when
        -- it registers its services. No DEFAULT here, so there is one place to change it. Last, so the publish adds it without a table rebuild.
        ,RequestTimeoutSeconds  INT                NULL
        ,CONSTRAINT FK_HashiCorpVaultSecretManagerConfiguration_SecretManager FOREIGN KEY (SecretManagerRowId) REFERENCES sec.SecretManager(RowId)
        ,CONSTRAINT PK_HashiCorpVaultSecretManagerConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by Id under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_HashiCorpVaultSecretManagerConfiguration_Id
    ON sec.HashiCorpVaultSecretManagerConfiguration(Id);
GO

CREATE INDEX IX_HashiCorpVaultSecretManagerConfiguration_IsCurrent
    ON sec.HashiCorpVaultSecretManagerConfiguration(IsCurrent);
GO

CREATE INDEX IX_HashiCorpVaultSecretManagerConfiguration_IsDeleted
    ON sec.HashiCorpVaultSecretManagerConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_HashiCorpVaultSecretManagerConfiguration_SecretManagerRowId_Current
    ON sec.HashiCorpVaultSecretManagerConfiguration(SecretManagerRowId)
    WHERE IsCurrent = 1;
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by SecretManagerRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_HashiCorpVaultSecretManagerConfiguration_SecretManagerRowId
    ON sec.HashiCorpVaultSecretManagerConfiguration(SecretManagerRowId);
GO
