-- The NotificationRule domain: Id, Name, Domain and Implementation, plus the fields a list of notification rules
-- shows (IsEnabled, NotificationServiceType, NotificationServiceName, Severity), so a list reads this
-- table alone. They live here and only here: reading a rule stamps them onto its implementation, and saving one
-- whose values differ writes a new version of this row from them (FDW-978, FDW-1005). Everything else a
-- NotificationRule is lives on notify.NotificationRuleConfiguration, reached through this row.
CREATE TABLE notify.NotificationRule
    (
    -- No value below has a DEFAULT (FDW-3580): a row states each one, and the store assumes none; a write that leaves one out fails.
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,[Name]              VARCHAR(256)      NOT NULL
        ,Domain              VARCHAR(100)      NOT NULL
        ,Implementation      VARCHAR(100)      NOT NULL
        ,IsEnabled                BIT                NOT NULL
        ,NotificationServiceType  VARCHAR(100)      NOT NULL
        ,NotificationServiceName  VARCHAR(200)      NOT NULL
        ,Severity                 VARCHAR(50)       NOT NULL
        ,TenantId            UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId   UNIQUEIDENTIFIER   NULL
        ,IsCurrent           BIT                NOT NULL DEFAULT 1
        ,IsDeleted           BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate       DATETIMEOFFSET     NULL
        ,CreateDate          DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy            VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf    VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate          DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy            VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf    VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT PK_NotificationRule PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_NotificationRule_Id
    ON notify.NotificationRule(Id);
GO

CREATE INDEX IX_NotificationRule_IsCurrent
    ON notify.NotificationRule(IsCurrent);
GO

CREATE INDEX IX_NotificationRule_IsDeleted
    ON notify.NotificationRule(IsDeleted);
GO

CREATE UNIQUE INDEX UX_NotificationRule_Name_Tenant_Current
    ON notify.NotificationRule([Name], TenantId)
    WHERE TenantId IS NOT NULL AND IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_NotificationRule_Name_Global_Current
    ON notify.NotificationRule([Name])
    WHERE TenantId IS NULL AND IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_NotificationRule_Id_Current
    ON notify.NotificationRule(Id)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_NotificationRule_TenantId
    ON notify.NotificationRule(TenantId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The NotificationRule domain -- names the implementation that holds each NotificationRule.',
    @level0type = N'SCHEMA', @level0name = N'notify',
    @level1type = N'TABLE',  @level1name = N'NotificationRule';
GO
