CREATE TABLE sec.UserSecretsSecretManagerConfiguration
    (
         RowId              INT IDENTITY(1,1) NOT NULL
        ,Id                 UNIQUEIDENTIFIER   NOT NULL
        ,SecretManagerRowId INT   NOT NULL
        ,IsEnabled          BIT                NOT NULL
        ,UserSecretsId      VARCHAR(256)      NULL
        ,SecretsFilePath    VARCHAR(500)      NULL
        ,ReloadOnChange     BIT                NOT NULL
        ,Optional           BIT                NOT NULL
        ,TenantId              UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId    UNIQUEIDENTIFIER   NULL
        ,IsCurrent          BIT                NOT NULL DEFAULT 1
        ,IsDeleted          BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate      DATETIMEOFFSET     NULL
        ,CreateDate         DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy           VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf   VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate         DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy           VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf   VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_UserSecretsSecretManagerConfiguration_SecretManager FOREIGN KEY (SecretManagerRowId) REFERENCES sec.SecretManager(RowId)
        ,CONSTRAINT PK_UserSecretsSecretManagerConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by Id under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_UserSecretsSecretManagerConfiguration_Id
    ON sec.UserSecretsSecretManagerConfiguration(Id);
GO

CREATE INDEX IX_UserSecretsSecretManagerConfiguration_IsCurrent
    ON sec.UserSecretsSecretManagerConfiguration(IsCurrent);
GO

CREATE INDEX IX_UserSecretsSecretManagerConfiguration_IsDeleted
    ON sec.UserSecretsSecretManagerConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_UserSecretsSecretManagerConfiguration_SecretManagerRowId_Current
    ON sec.UserSecretsSecretManagerConfiguration(SecretManagerRowId)
    WHERE IsCurrent = 1;
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by SecretManagerRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_UserSecretsSecretManagerConfiguration_SecretManagerRowId
    ON sec.UserSecretsSecretManagerConfiguration(SecretManagerRowId);
GO
