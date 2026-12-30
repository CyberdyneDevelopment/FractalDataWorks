-- FDW-1884 (webhook triggers). The WebhookTrigger domain: the name of each webhook trigger and the implementation that holds it. It is written once and never re-versioned, so Id is unique across every row; what changes (the pipeline, the secret, the roles, the mappings) lives on the implementation row, which is versioned on its own. A webhook is called by name from outside the platform with no sign-in, so a name is unique across the whole platform, not per tenant.
CREATE TABLE pipe.WebhookTrigger
    (
         RowId                                 INT IDENTITY(1,1)     NOT NULL
        ,Id                                    UNIQUEIDENTIFIER      NOT NULL
        ,[Name]                                VARCHAR(200)          NOT NULL
        ,Domain                                VARCHAR(100)          NOT NULL
        ,Implementation                        VARCHAR(100)          NOT NULL
        ,TenantId                              UNIQUEIDENTIFIER      NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId                     UNIQUEIDENTIFIER      NULL
        ,IsCurrent                             BIT                   NOT NULL DEFAULT 1
        ,IsDeleted                             BIT                   NOT NULL DEFAULT 0
        ,SrcCreateDate                         DATETIMEOFFSET        NULL
        ,CreateDate                            DATETIMEOFFSET        NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                              VARCHAR(128)          NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf                      VARCHAR(128)          NOT NULL DEFAULT (suser_sname())
        ,ModifyDate                            DATETIMEOFFSET        NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                              VARCHAR(128)          NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf                      VARCHAR(128)          NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT PK_WebhookTrigger PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_WebhookTrigger_Id
    ON pipe.WebhookTrigger(Id);
GO

CREATE INDEX IX_WebhookTrigger_IsCurrent
    ON pipe.WebhookTrigger(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_WebhookTrigger_IsDeleted
    ON pipe.WebhookTrigger(IsDeleted);
GO

CREATE INDEX IX_WebhookTrigger_Implementation
    ON pipe.WebhookTrigger(Implementation);
GO

-- Why unfiltered: a domain row is written once and never re-versioned, so Id is unique across every row.
CREATE UNIQUE INDEX UX_WebhookTrigger_Id
    ON pipe.WebhookTrigger(Id);
GO

-- Why the name alone, not the name per tenant: the address POST /etl/webhooks/{name} carries no tenant, and an anonymous call must find exactly one trigger by it. A deleted trigger frees its name.
CREATE UNIQUE INDEX UX_WebhookTrigger_Name_Current
    ON pipe.WebhookTrigger([Name])
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_WebhookTrigger_TenantId
    ON pipe.WebhookTrigger(TenantId);
GO

EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'The WebhookTrigger domain: names each webhook trigger and the implementation that holds it (FDW-1884).', @level0type=N'SCHEMA', @level0name=N'pipe', @level1type=N'TABLE', @level1name=N'WebhookTrigger';
GO
