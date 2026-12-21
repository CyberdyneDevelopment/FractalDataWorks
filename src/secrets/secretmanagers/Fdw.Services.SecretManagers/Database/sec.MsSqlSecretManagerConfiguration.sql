CREATE TABLE sec.MsSqlSecretManagerConfiguration
    (
         RowId                   INT IDENTITY(1,1) NOT NULL
        ,SecretManagerRowId      INT   NOT NULL
        ,Server                  VARCHAR(200)      NOT NULL
        ,[Database]              VARCHAR(200)      NOT NULL
        ,Port                    INT                NOT NULL
        ,AuthenticationType      VARCHAR(100)      NULL
        ,Username                VARCHAR(256)      NULL
        ,SecretKeyName           VARCHAR(256)      NULL
        ,SecretManagerName       VARCHAR(256)      NULL
        ,TrustServerCertificate  BIT                NOT NULL
        ,Encrypt                 BIT                NOT NULL
        ,[Schema]                VARCHAR(128)      NOT NULL
        ,TableName               VARCHAR(128)      NOT NULL
        -- Why nullable, no DEFAULT (FDW-3284): null means "this secret manager states no command timeout", and the default its secret manager type declares
        -- gives it one (FDW-4904), which a host changes at registration. No number is assumed by the store.
        ,CommandTimeoutSeconds   INT                NULL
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
        ,CONSTRAINT FK_MsSqlSecretManagerConfiguration_SecretManager FOREIGN KEY (SecretManagerRowId) REFERENCES sec.SecretManager(RowId)
        ,CONSTRAINT PK_MsSqlSecretManagerConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_MsSqlSecretManagerConfiguration_IsCurrent
    ON sec.MsSqlSecretManagerConfiguration(IsCurrent);
GO

CREATE INDEX IX_MsSqlSecretManagerConfiguration_IsDeleted
    ON sec.MsSqlSecretManagerConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_MsSqlSecretManagerConfiguration_SecretManagerRowId_Current
    ON sec.MsSqlSecretManagerConfiguration(SecretManagerRowId)
    WHERE IsCurrent = 1;
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by SecretManagerRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_MsSqlSecretManagerConfiguration_SecretManagerRowId
    ON sec.MsSqlSecretManagerConfiguration(SecretManagerRowId);
GO

