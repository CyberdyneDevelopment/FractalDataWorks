CREATE TABLE sec.Secret
    (
         RowId              INT IDENTITY(1,1) NOT NULL
        ,SecretKey          VARCHAR(256)       NOT NULL
        ,SecretValue        VARCHAR(MAX)       NOT NULL
        ,Version            INT                 NOT NULL DEFAULT 1
        ,SecretType         VARCHAR(50)        NOT NULL DEFAULT 'Password'
        ,Description        VARCHAR(500)       NULL
        ,ExpiresAt          DATETIME2           NULL
        ,TenantId              UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId    UNIQUEIDENTIFIER   NULL
        ,IsCurrent          BIT                 NOT NULL DEFAULT 1
        ,IsDeleted          BIT                 NOT NULL DEFAULT 0
        ,SrcCreateDate      DATETIMEOFFSET(0)   NULL
        ,CreateDate         DATETIMEOFFSET(7)   NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy           VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf   VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,ModifyDate         DATETIMEOFFSET(7)   NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy           VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf   VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT PK_Secret PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE UNIQUE INDEX UX_Secret_SecretKey_Current
    ON sec.Secret(SecretKey)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_Secret_SecretKey
    ON sec.Secret(SecretKey);
GO

CREATE INDEX IX_Secret_IsDeleted
    ON sec.Secret(IsDeleted);
GO

CREATE INDEX IX_Secret_IsCurrent
    ON sec.Secret(IsCurrent);
GO
