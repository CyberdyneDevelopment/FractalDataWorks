CREATE TABLE auth.JwtTokenManagerConfiguration
    (
         RowId                INT IDENTITY(1,1) NOT NULL
        ,TokenManagerRowId    INT                NOT NULL
        ,Issuer               VARCHAR(500)       NULL
        ,AccessTokenLifetime  VARCHAR(50)        NULL
        ,SecretManagerName    VARCHAR(256)      NULL
        ,SecretKeyName        VARCHAR(256)      NULL
        ,TenantId             UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId    UNIQUEIDENTIFIER   NULL
        ,IsCurrent            BIT                NOT NULL DEFAULT 1
        ,IsDeleted            BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate        DATETIMEOFFSET     NULL
        ,CreateDate           DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy             VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf     VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,ModifyDate           DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy             VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf     VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_JwtTokenManagerConfiguration_TokenManager FOREIGN KEY (TokenManagerRowId) REFERENCES auth.TokenManager(RowId)
        ,CONSTRAINT PK_JwtTokenManagerConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_JwtTokenManagerConfiguration_IsCurrent
    ON auth.JwtTokenManagerConfiguration(IsCurrent);
GO

CREATE INDEX IX_JwtTokenManagerConfiguration_IsDeleted
    ON auth.JwtTokenManagerConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_JwtTokenManagerConfiguration_TokenManagerRowId_Current
    ON auth.JwtTokenManagerConfiguration(TokenManagerRowId)
    WHERE IsCurrent = 1;
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by TokenManagerRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_JwtTokenManagerConfiguration_TokenManagerRowId
    ON auth.JwtTokenManagerConfiguration(TokenManagerRowId);
GO
