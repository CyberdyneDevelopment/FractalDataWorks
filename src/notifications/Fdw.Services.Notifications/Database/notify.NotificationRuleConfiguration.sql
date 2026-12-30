-- The NotificationRule implementation: everything a NotificationRule carries beyond the fields its list shows, which
-- live on notify.NotificationRule (Description, IsEnabled, NotificationServiceType, NotificationServiceName, Severity).
-- Reached only through its domain row --
-- NotificationRuleRowId is the foreign key to the domain row; the implementation carries no Id of its own.
CREATE TABLE notify.NotificationRuleConfiguration
    (
    -- No value below has a DEFAULT (FDW-3580): a row states each one, and the store assumes none; a write that leaves one out fails.
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,NotificationRuleRowId    INT                NOT NULL
        ,ScheduleId               UNIQUEIDENTIFIER   NULL
        ,PipelineId               UNIQUEIDENTIFIER   NULL
        ,WorkflowId               UNIQUEIDENTIFIER   NULL
        ,ConditionOperator        VARCHAR(50)       NOT NULL
        ,Template                 VARCHAR(MAX)      NULL
        ,CooldownMinutes          INT                NULL
        ,LastNotificationSent     DATETIMEOFFSET     NULL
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
        ,CONSTRAINT FK_NotificationRuleConfiguration_NotificationRule FOREIGN KEY (NotificationRuleRowId) REFERENCES notify.NotificationRule(RowId)
        ,CONSTRAINT FK_NotificationRuleConfiguration_Pipeline FOREIGN KEY (PipelineId) REFERENCES pipe.Pipeline(Id)
        ,CONSTRAINT PK_NotificationRuleConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by Id under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_NotificationRuleConfiguration_Id
    ON notify.NotificationRuleConfiguration(Id);
GO

CREATE INDEX IX_NotificationRuleConfiguration_IsCurrent
    ON notify.NotificationRuleConfiguration(IsCurrent);
GO

CREATE INDEX IX_NotificationRuleConfiguration_IsDeleted
    ON notify.NotificationRuleConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_NotificationRuleConfiguration_NotificationRuleRowId_Current
    ON notify.NotificationRuleConfiguration(NotificationRuleRowId)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_NotificationRuleConfiguration_PipelineId
    ON notify.NotificationRuleConfiguration(PipelineId)
    WHERE PipelineId IS NOT NULL;
GO

CREATE INDEX IX_NotificationRuleConfiguration_ScheduleId
    ON notify.NotificationRuleConfiguration(ScheduleId)
    WHERE ScheduleId IS NOT NULL;
GO

CREATE INDEX IX_NotificationRuleConfiguration_WorkflowId
    ON notify.NotificationRuleConfiguration(WorkflowId)
    WHERE WorkflowId IS NOT NULL;
GO

CREATE INDEX IX_NotificationRuleConfiguration_TenantId
    ON notify.NotificationRuleConfiguration(TenantId);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by NotificationRuleRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_NotificationRuleConfiguration_NotificationRuleRowId
    ON notify.NotificationRuleConfiguration(NotificationRuleRowId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The NotificationRule configuration.',
    @level0type = N'SCHEMA', @level0name = N'notify',
    @level1type = N'TABLE',  @level1name = N'NotificationRuleConfiguration';
GO
