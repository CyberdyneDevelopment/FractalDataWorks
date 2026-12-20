-- Typed body for the client-credentials identity mechanism — a service proving its identity with
-- an OAuth 2.0 client-credentials grant against any conforming token endpoint. FDW's own OpenIddict
-- authorization server is the usual target, so no external IdP need be involved.
-- Why no ClientSecret column: the secret is resolved through a SecretManager at acquisition time.
-- SecretManagerName/SecretKeyName name WHERE it lives; storing the value here would put a
-- long-lived credential at rest in the configuration database, which is the exposure this domain
-- exists to reduce.
CREATE TABLE sec.ClientCredentialsIdentityConfiguration
    (
         RowId                INT IDENTITY(1,1) NOT NULL
        ,Id                   UNIQUEIDENTIFIER   NOT NULL
        ,IdentityRowId        INT                NOT NULL
        ,Issuer               VARCHAR(500)      NOT NULL
        ,TokenEndpoint        VARCHAR(500)      NOT NULL
        ,ClientId             VARCHAR(256)      NOT NULL
        ,SecretManagerName    VARCHAR(256)      NOT NULL
        ,SecretKeyName        VARCHAR(256)      NOT NULL
        ,Scopes               VARCHAR(1000)     NULL
        ,TenantId             UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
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
        ,SecretReferenceStatedBy UNIQUEIDENTIFIER NULL
        ,CONSTRAINT FK_ClientCredentialsIdentityConfiguration_Identity FOREIGN KEY (IdentityRowId) REFERENCES sec.[Identity](RowId)
        ,CONSTRAINT PK_ClientCredentialsIdentityConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_ClientCredentialsIdentityConfiguration_IsCurrent
    ON sec.ClientCredentialsIdentityConfiguration(IsCurrent);
GO

CREATE INDEX IX_ClientCredentialsIdentityConfiguration_IsDeleted
    ON sec.ClientCredentialsIdentityConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_ClientCredentialsIdentityConfiguration_IdentityRowId_Current
    ON sec.ClientCredentialsIdentityConfiguration(IdentityRowId)
    WHERE IsCurrent = 1;
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by Id with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_ClientCredentialsIdentityConfiguration_Id
    ON sec.ClientCredentialsIdentityConfiguration(Id);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by IdentityRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_ClientCredentialsIdentityConfiguration_IdentityRowId
    ON sec.ClientCredentialsIdentityConfiguration(IdentityRowId);
GO
