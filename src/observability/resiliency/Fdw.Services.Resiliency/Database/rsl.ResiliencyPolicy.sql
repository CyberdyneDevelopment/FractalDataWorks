CREATE TABLE rsl.ResiliencyPolicy
    (
         RowId                      INT IDENTITY(1,1) NOT NULL
        ,Id                         UNIQUEIDENTIFIER   NOT NULL
        ,[Name]                     VARCHAR(200)      NOT NULL
        -- Why: Implementation discriminates which child table holds the strategy config.
        -- Values: PollyRetry, PrimaryBackup, RetryNotify, None
        ,Domain                     VARCHAR(100)      NOT NULL
        ,Implementation             VARCHAR(100)      NOT NULL
        ,TenantId                   UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId    UNIQUEIDENTIFIER   NULL
        ,IsCurrent                  BIT                NOT NULL DEFAULT 1
        ,IsDeleted                  BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate              DATETIMEOFFSET     NULL
        ,CreateDate                 DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                   VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf           VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate                 DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                   VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf           VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT PK_ResiliencyPolicy PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_ResiliencyPolicy_Id
    ON rsl.ResiliencyPolicy(Id);
GO

CREATE INDEX IX_ResiliencyPolicy_IsCurrent
    ON rsl.ResiliencyPolicy(IsCurrent);
GO

CREATE INDEX IX_ResiliencyPolicy_IsDeleted
    ON rsl.ResiliencyPolicy(IsDeleted);
GO

CREATE INDEX IX_ResiliencyPolicy_Name
    ON rsl.ResiliencyPolicy([Name]);
GO

CREATE UNIQUE INDEX UX_ResiliencyPolicy_Id_Current
    ON rsl.ResiliencyPolicy(Id)
    WHERE IsCurrent = 1;
GO

CREATE UNIQUE INDEX UX_ResiliencyPolicy_Name_Current
    ON rsl.ResiliencyPolicy([Name])
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_ResiliencyPolicy_TenantId
    ON rsl.ResiliencyPolicy(TenantId);
GO
