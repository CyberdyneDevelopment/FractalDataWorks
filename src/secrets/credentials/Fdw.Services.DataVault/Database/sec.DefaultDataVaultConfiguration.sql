CREATE TABLE sec.DefaultDataVaultConfiguration
    (
         RowId             INT IDENTITY(1,1) NOT NULL
        ,DataVaultRowId    INT   NOT NULL
        -- Why: the vault rides a connection resolved by NAME (conn.Connection.Name) at Initialize
        -- (system context) rather than by Id — a name lookup is stable and avoids an RLS-filtered
        -- request-time read. SecretManagerName + PepperSecretName are POINTERS ONLY (never the secret
        -- value): the named secret manager resolves the pepper (HMAC key) named by PepperSecretName.
        -- All three fail loud at vault resolution if missing.
        ,ConnectionName    VARCHAR(256)      NOT NULL
        ,SecretManagerName VARCHAR(256)      NOT NULL
        ,PepperSecretName  VARCHAR(256)      NOT NULL
        ,TenantId          UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId UNIQUEIDENTIFIER   NULL
        ,IsCurrent         BIT                NOT NULL DEFAULT 1
        ,IsDeleted         BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate     DATETIMEOFFSET     NULL
        ,CreateDate        DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy          VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf  VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate        DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy          VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf  VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        -- Why: the administrator who stated the pepper reference (SecretManagerName and PepperSecretName); NULL when none did, and the vault is then refused when it is used (FDW-9354).
        ,SecretReferenceStatedBy UNIQUEIDENTIFIER NULL
        ,CONSTRAINT FK_DefaultDataVaultConfiguration_DataVault FOREIGN KEY (DataVaultRowId) REFERENCES sec.DataVault(RowId)
        ,CONSTRAINT PK_DefaultDataVaultConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_DefaultDataVaultConfiguration_IsCurrent
    ON sec.DefaultDataVaultConfiguration(IsCurrent);
GO

CREATE INDEX IX_DefaultDataVaultConfiguration_IsDeleted
    ON sec.DefaultDataVaultConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_DefaultDataVaultConfiguration_DataVaultRowId_Current
    ON sec.DefaultDataVaultConfiguration(DataVaultRowId)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_DefaultDataVaultConfiguration_TenantId
    ON sec.DefaultDataVaultConfiguration(TenantId);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by DataVaultRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_DefaultDataVaultConfiguration_DataVaultRowId
    ON sec.DefaultDataVaultConfiguration(DataVaultRowId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Typed body for DefaultDataVault instances. Stores the single connection reference that backs the vault''s credential storage.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'DefaultDataVaultConfiguration';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Version-specific surrogate primary key. Assigned by the database via newsequentialid().',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'DefaultDataVaultConfiguration',
    @level2type = N'COLUMN', @level2name = N'RowId';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Foreign key to the parent sec.DataVault(RowId). Version-on-write: joins on the specific parent version that was current when this typed body was written.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'DefaultDataVaultConfiguration',
    @level2type = N'COLUMN', @level2name = N'DataVaultRowId';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Name of the conn.Connection that backs this vault''s secret storage. Resolved by name at Initialize (system context); no hard FK because conn.Connection.Name is not unique across versions.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'DefaultDataVaultConfiguration',
    @level2type = N'COLUMN', @level2name = N'ConnectionName';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Name of the SecretManager that resolves this vault''s pepper (HMAC key). A pointer only — never the secret value.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'DefaultDataVaultConfiguration',
    @level2type = N'COLUMN', @level2name = N'SecretManagerName';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Name of the pepper secret within the SecretManager (e.g. CREDENTIAL_PEPPER → FDW_SECRET_CREDENTIAL_PEPPER). A pointer only — never the secret value.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'DefaultDataVaultConfiguration',
    @level2type = N'COLUMN', @level2name = N'PepperSecretName';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Tenant this typed body belongs to. NULL for global/system vaults.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'DefaultDataVaultConfiguration',
    @level2type = N'COLUMN', @level2name = N'TenantId';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Visibility group controlling which tenants or roles can read this record.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'DefaultDataVaultConfiguration',
    @level2type = N'COLUMN', @level2name = N'VisibilityGroupId';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'1 for the current (live) version; 0 for superseded versions.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'DefaultDataVaultConfiguration',
    @level2type = N'COLUMN', @level2name = N'IsCurrent';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Soft-delete flag. 1 means this record has been deleted.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'DefaultDataVaultConfiguration',
    @level2type = N'COLUMN', @level2name = N'IsDeleted';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'CreateDate from the original source system, if migrated.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'DefaultDataVaultConfiguration',
    @level2type = N'COLUMN', @level2name = N'SrcCreateDate';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Timestamp when this version record was inserted.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'DefaultDataVaultConfiguration',
    @level2type = N'COLUMN', @level2name = N'CreateDate';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Database login that performed the INSERT.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'DefaultDataVaultConfiguration',
    @level2type = N'COLUMN', @level2name = N'CreateBy';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Application user on whose behalf the INSERT was performed.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'DefaultDataVaultConfiguration',
    @level2type = N'COLUMN', @level2name = N'CreateOnBehalfOf';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Timestamp of the most recent write to this record.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'DefaultDataVaultConfiguration',
    @level2type = N'COLUMN', @level2name = N'ModifyDate';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Database login that performed the most recent write.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'DefaultDataVaultConfiguration',
    @level2type = N'COLUMN', @level2name = N'ModifyBy';
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description',
    @value = N'Application user on whose behalf the most recent write was performed.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'DefaultDataVaultConfiguration',
    @level2type = N'COLUMN', @level2name = N'ModifyOnBehalfOf';
GO
