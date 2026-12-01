CREATE TABLE notify.NotificationRecipient
    (
    -- No value below has a DEFAULT (FDW-3580): a row states each one, and the store assumes none; a write that leaves one out fails.
         RowId                   INT IDENTITY(1,1) NOT NULL
        ,NotificationRuleConfigurationId      UNIQUEIDENTIFIER   NOT NULL
        ,NotificationRuleConfigurationRowId   INT   NOT NULL
        ,Id                      UNIQUEIDENTIFIER   NOT NULL
        ,[Name]                  VARCHAR(200)      NOT NULL
        ,Recipient               VARCHAR(500)      NOT NULL
        ,RecipientType           VARCHAR(50)       NOT NULL
        ,DisplayName             VARCHAR(200)      NULL
        ,IsEnabled               BIT                NOT NULL
        ,Ordinal                 INT                NOT NULL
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
        ,CONSTRAINT FK_NotificationRecipient_NotificationRuleConfiguration FOREIGN KEY (NotificationRuleConfigurationRowId) REFERENCES notify.NotificationRuleConfiguration(RowId)
        ,CONSTRAINT PK_NotificationRecipient PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_NotificationRecipient_IsCurrent
    ON notify.NotificationRecipient(IsCurrent);
GO

CREATE INDEX IX_NotificationRecipient_IsDeleted
    ON notify.NotificationRecipient(IsDeleted);
GO

CREATE INDEX IX_NotificationRecipient_NotificationRuleId
    ON notify.NotificationRecipient(NotificationRuleConfigurationId);
GO

CREATE INDEX IX_NotificationRecipient_RecipientType
    ON notify.NotificationRecipient(RecipientType);
GO

CREATE INDEX IX_NotificationRecipient_TenantId
    ON notify.NotificationRecipient(TenantId);
GO
