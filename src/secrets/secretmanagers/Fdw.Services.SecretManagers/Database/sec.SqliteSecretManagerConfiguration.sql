CREATE TABLE sec.SqliteSecretManagerConfiguration
    (
         RowId                   INT IDENTITY(1,1) NOT NULL
        ,SecretManagerRowId      INT                NOT NULL
        -- Why: DataSource is the SQLite file path (or :memory:). The runtime Secret table
        -- within that file is created by the manager at startup — it does NOT live in
        -- ConfigurationDb. Only the manager's own configuration record lives here.
        ,DataSource              VARCHAR(500)      NOT NULL
        ,TableName               VARCHAR(128)      NOT NULL
        -- Why nullable, no DEFAULT (FDW-3284): null means "this secret manager states no command timeout", and the default its secret manager type declares
        -- gives it one (FDW-4904), which a host changes at registration. No number is assumed by the store.
        ,CommandTimeoutSeconds   INT                NULL
        ,TenantId                UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId       UNIQUEIDENTIFIER   NULL
        ,IsCurrent               BIT                NOT NULL DEFAULT 1
        ,IsDeleted               BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate           DATETIMEOFFSET     NULL
        ,CreateDate              DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf        VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate              DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf        VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_SqliteSecretManagerConfiguration_SecretManager FOREIGN KEY (SecretManagerRowId) REFERENCES sec.SecretManager(RowId)
        ,CONSTRAINT PK_SqliteSecretManagerConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_SqliteSecretManagerConfiguration_IsCurrent
    ON sec.SqliteSecretManagerConfiguration(IsCurrent);
GO

CREATE INDEX IX_SqliteSecretManagerConfiguration_IsDeleted
    ON sec.SqliteSecretManagerConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_SqliteSecretManagerConfiguration_SecretManagerRowId_Current
    ON sec.SqliteSecretManagerConfiguration(SecretManagerRowId)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_SqliteSecretManagerConfiguration_TenantId
    ON sec.SqliteSecretManagerConfiguration(TenantId);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by SecretManagerRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_SqliteSecretManagerConfiguration_SecretManagerRowId
    ON sec.SqliteSecretManagerConfiguration(SecretManagerRowId);
GO
