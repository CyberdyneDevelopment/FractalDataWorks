CREATE TABLE sec.SqlCredentialServiceConfiguration
    (
         RowId                  INT IDENTITY(1,1) NOT NULL
        ,CredentialServiceRowId INT   NOT NULL
        -- Why: CredentialVaultName is the name of the credential data vault (sec.DataVault.Name)
        -- this service runs its vault commands against. Stored as a name (not a hard FK) because
        -- the application resolves the vault by name through IDataVaultProvider at runtime.
        ,CredentialVaultName    VARCHAR(200)      NOT NULL
        ,SecretManagerName      VARCHAR(200)      NOT NULL
        ,HmacKeySecretName      VARCHAR(200)      NOT NULL
        -- Why: CredentialPrefix is the leading text of every agent key and personal access token this
        -- service mints (e.g. fdx_). A credential is recognised as this service's by it, so changing it
        -- stops every previously minted credential from being recognised.
        ,CredentialPrefix       VARCHAR(50)       NOT NULL
        ,Environment            VARCHAR(100)      NOT NULL
        ,MaxTokensPerUser       INT                NOT NULL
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
        ,CONSTRAINT FK_SqlCredentialServiceConfiguration_CredentialService FOREIGN KEY (CredentialServiceRowId) REFERENCES sec.CredentialService(RowId)
        ,CONSTRAINT PK_SqlCredentialServiceConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_SqlCredentialServiceConfiguration_IsCurrent
    ON sec.SqlCredentialServiceConfiguration(IsCurrent);
GO

CREATE INDEX IX_SqlCredentialServiceConfiguration_IsDeleted
    ON sec.SqlCredentialServiceConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_SqlCredentialServiceConfiguration_CredentialServiceRowId_Current
    ON sec.SqlCredentialServiceConfiguration(CredentialServiceRowId)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_SqlCredentialServiceConfiguration_TenantId
    ON sec.SqlCredentialServiceConfiguration(TenantId);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by CredentialServiceRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_SqlCredentialServiceConfiguration_CredentialServiceRowId
    ON sec.SqlCredentialServiceConfiguration(CredentialServiceRowId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Typed body for SqlCredentialService instances. Stores the credential policy: the backing vault name, the secret manager + HMAC key name for PAT hashing, the minted credential prefix, the token environment segment, and the per-user token limit.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'SqlCredentialServiceConfiguration';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Version-specific surrogate primary key. Assigned by the database via newsequentialid().',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'SqlCredentialServiceConfiguration',
    @level2type = N'COLUMN', @level2name = N'RowId';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Foreign key to the parent sec.CredentialService(RowId). Version-on-write: joins on the specific parent version that was current when this typed body was written.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'SqlCredentialServiceConfiguration',
    @level2type = N'COLUMN', @level2name = N'CredentialServiceRowId';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Name of the credential data vault (sec.DataVault.Name) this service executes its vault commands against. Resolved by name through IDataVaultProvider at runtime; no hard FK.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'SqlCredentialServiceConfiguration',
    @level2type = N'COLUMN', @level2name = N'CredentialVaultName';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Name of the secret manager (sec.SecretManager.Name) that holds the HMAC-SHA-256 key used to hash personal access tokens.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'SqlCredentialServiceConfiguration',
    @level2type = N'COLUMN', @level2name = N'SecretManagerName';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Secret key name within the secret manager that carries the HMAC-SHA-256 key.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'SqlCredentialServiceConfiguration',
    @level2type = N'COLUMN', @level2name = N'HmacKeySecretName';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Leading text of every agent key and personal access token this service mints (e.g. fdx_). Agent keys continue with agent_, personal access tokens with the Environment segment. Required; changing it stops previously minted credentials from being recognised.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'SqlCredentialServiceConfiguration',
    @level2type = N'COLUMN', @level2name = N'CredentialPrefix';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Environment segment embedded in generated personal access tokens (e.g. prod, dev).',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'SqlCredentialServiceConfiguration',
    @level2type = N'COLUMN', @level2name = N'Environment';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Maximum number of active personal access tokens allowed per user.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'SqlCredentialServiceConfiguration',
    @level2type = N'COLUMN', @level2name = N'MaxTokensPerUser';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Tenant this typed body belongs to. NULL for global/system services.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'SqlCredentialServiceConfiguration',
    @level2type = N'COLUMN', @level2name = N'TenantId';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Visibility group controlling which tenants or roles can read this record.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'SqlCredentialServiceConfiguration',
    @level2type = N'COLUMN', @level2name = N'VisibilityGroupId';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'1 for the current (live) version; 0 for superseded versions.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'SqlCredentialServiceConfiguration',
    @level2type = N'COLUMN', @level2name = N'IsCurrent';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Soft-delete flag. 1 means this record has been deleted.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'SqlCredentialServiceConfiguration',
    @level2type = N'COLUMN', @level2name = N'IsDeleted';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'CreateDate from the original source system, if migrated.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'SqlCredentialServiceConfiguration',
    @level2type = N'COLUMN', @level2name = N'SrcCreateDate';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Timestamp when this version record was inserted.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'SqlCredentialServiceConfiguration',
    @level2type = N'COLUMN', @level2name = N'CreateDate';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Database login that performed the INSERT.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'SqlCredentialServiceConfiguration',
    @level2type = N'COLUMN', @level2name = N'CreateBy';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Application user on whose behalf the INSERT was performed.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'SqlCredentialServiceConfiguration',
    @level2type = N'COLUMN', @level2name = N'CreateOnBehalfOf';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Timestamp of the most recent write to this record.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'SqlCredentialServiceConfiguration',
    @level2type = N'COLUMN', @level2name = N'ModifyDate';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Database login that performed the most recent write.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'SqlCredentialServiceConfiguration',
    @level2type = N'COLUMN', @level2name = N'ModifyBy';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Application user on whose behalf the most recent write was performed.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'SqlCredentialServiceConfiguration',
    @level2type = N'COLUMN', @level2name = N'ModifyOnBehalfOf';
GO
