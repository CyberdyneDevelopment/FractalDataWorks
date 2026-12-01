CREATE TABLE notify.NotificationCondition
    (
    -- No value below has a DEFAULT (FDW-3580): a row states each one, and the store assumes none; a write that leaves one out fails.
         RowId                   INT IDENTITY(1,1) NOT NULL
        ,NotificationRuleConfigurationId      UNIQUEIDENTIFIER   NOT NULL
        ,NotificationRuleConfigurationRowId   INT   NOT NULL
        ,Id                      UNIQUEIDENTIFIER   NOT NULL
        ,[Name]                  VARCHAR(200)      NOT NULL
        ,ConditionType           VARCHAR(50)       NOT NULL
        ,Threshold               INT                NULL
        ,DurationTicks           BIGINT             NULL
        ,Field                   VARCHAR(200)      NULL
        ,Operator                VARCHAR(50)       NULL
        ,[Value]                 VARCHAR(MAX)      NULL
        ,Expression              VARCHAR(MAX)      NULL
        ,Ordinal                 INT                NOT NULL
        ,IsNegated               BIT                NOT NULL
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
        ,CONSTRAINT FK_NotificationCondition_NotificationRuleConfiguration FOREIGN KEY (NotificationRuleConfigurationRowId) REFERENCES notify.NotificationRuleConfiguration(RowId)
        ,CONSTRAINT PK_NotificationCondition PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_NotificationCondition_ConditionType
    ON notify.NotificationCondition(ConditionType);
GO

CREATE INDEX IX_NotificationCondition_IsCurrent
    ON notify.NotificationCondition(IsCurrent);
GO

CREATE INDEX IX_NotificationCondition_IsDeleted
    ON notify.NotificationCondition(IsDeleted);
GO

CREATE INDEX IX_NotificationCondition_NotificationRuleId
    ON notify.NotificationCondition(NotificationRuleConfigurationId);
GO

CREATE INDEX IX_NotificationCondition_TenantId
    ON notify.NotificationCondition(TenantId);
GO
