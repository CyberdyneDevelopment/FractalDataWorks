-- Typed body for the JWT-assertion identity mechanism — a workload proving its identity with a
-- signed client assertion (RFC 7523) minted for it by an external OIDC issuer.
-- Why there is no secret column of any kind here: this mechanism has no static secret. The workload
-- presents an assertion an external OIDC issuer already minted for it, and AssertionSource /
-- AssertionLocation only describe HOW and WHERE to read that short-lived assertion at runtime.
CREATE TABLE sec.JwtAssertionIdentityConfiguration
    (
         RowId                INT IDENTITY(1,1) NOT NULL
        ,Id                   UNIQUEIDENTIFIER   NOT NULL
        ,IdentityRowId        INT                NOT NULL
        ,Issuer               VARCHAR(500)      NOT NULL
        ,TokenEndpoint        VARCHAR(500)      NOT NULL
        ,ClientId             VARCHAR(256)      NOT NULL
        ,AssertionSource      VARCHAR(100)      NOT NULL
        ,AssertionLocation    VARCHAR(500)      NOT NULL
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
        ,CONSTRAINT FK_JwtAssertionIdentityConfiguration_Identity FOREIGN KEY (IdentityRowId) REFERENCES sec.[Identity](RowId)
        ,CONSTRAINT PK_JwtAssertionIdentityConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_JwtAssertionIdentityConfiguration_IsCurrent
    ON sec.JwtAssertionIdentityConfiguration(IsCurrent);
GO

CREATE INDEX IX_JwtAssertionIdentityConfiguration_IsDeleted
    ON sec.JwtAssertionIdentityConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_JwtAssertionIdentityConfiguration_IdentityRowId_Current
    ON sec.JwtAssertionIdentityConfiguration(IdentityRowId)
    WHERE IsCurrent = 1;
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by Id with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_JwtAssertionIdentityConfiguration_Id
    ON sec.JwtAssertionIdentityConfiguration(Id);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by IdentityRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_JwtAssertionIdentityConfiguration_IdentityRowId
    ON sec.JwtAssertionIdentityConfiguration(IdentityRowId);
GO
