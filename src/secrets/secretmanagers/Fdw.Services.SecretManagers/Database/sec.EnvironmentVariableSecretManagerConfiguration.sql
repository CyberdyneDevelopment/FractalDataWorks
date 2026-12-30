CREATE TABLE sec.EnvironmentVariableSecretManagerConfiguration
    (
         RowId                INT IDENTITY(1,1) NOT NULL
        ,SecretManagerRowId   INT   NOT NULL
        ,IsEnabled            BIT                NOT NULL
        ,Prefix               VARCHAR(100)      NOT NULL
        ,CaseSensitive        BIT                NOT NULL
        ,Separator            VARCHAR(10)       NOT NULL
        ,StripPrefix          BIT                NOT NULL
        ,Target               VARCHAR(50)       NOT NULL
        ,TenantId              UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId    UNIQUEIDENTIFIER   NULL
        ,IsCurrent            BIT                NOT NULL DEFAULT 1
        ,IsDeleted            BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate        DATETIMEOFFSET     NULL
        ,CreateDate           DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy             VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf     VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate           DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy             VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf     VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_EnvironmentVariableSecretManagerConfiguration_SecretManager FOREIGN KEY (SecretManagerRowId) REFERENCES sec.SecretManager(RowId)
        ,CONSTRAINT PK_EnvironmentVariableSecretManagerConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_EnvironmentVariableSecretManagerConfiguration_IsCurrent
    ON sec.EnvironmentVariableSecretManagerConfiguration(IsCurrent);
GO

CREATE INDEX IX_EnvironmentVariableSecretManagerConfiguration_IsDeleted
    ON sec.EnvironmentVariableSecretManagerConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_EnvironmentVariableSecretManagerConfiguration_SecretManagerRowId_Current
    ON sec.EnvironmentVariableSecretManagerConfiguration(SecretManagerRowId)
    WHERE IsCurrent = 1;
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by SecretManagerRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_EnvironmentVariableSecretManagerConfiguration_SecretManagerRowId
    ON sec.EnvironmentVariableSecretManagerConfiguration(SecretManagerRowId);
GO

