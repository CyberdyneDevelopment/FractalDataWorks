-- The Alert policy type (FDW-9493; the escalation policy before 1.9): when an alert is raised and how it climbs its levels. Reached only through its domain row,
-- workflow.Policy; PolicyRowId is the foreign key to that row.
CREATE TABLE workflow.AlertPolicyConfiguration
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,PolicyRowId            INT                NOT NULL
        ,IsEnabled              BIT                NOT NULL
        ,ItemType               VARCHAR(50)       NULL
        ,WorkflowId             UNIQUEIDENTIFIER   NULL
        ,ScheduleId             UNIQUEIDENTIFIER   NULL
        ,MaxEscalationLevel     INT                NOT NULL
        ,CooldownMinutes        INT                NOT NULL
        ,ConditionExpression    VARCHAR(MAX)      NULL
        ,MaxRetries             INT                NOT NULL
        ,RetryDelaySeconds      INT                NOT NULL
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
        ,CONSTRAINT FK_AlertPolicyConfiguration_Policy FOREIGN KEY (PolicyRowId) REFERENCES workflow.Policy(RowId)
        ,CONSTRAINT PK_AlertPolicyConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by Id under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_AlertPolicyConfiguration_Id
    ON workflow.AlertPolicyConfiguration(Id);
GO

CREATE INDEX IX_AlertPolicyConfiguration_IsCurrent
    ON workflow.AlertPolicyConfiguration(IsCurrent);
GO

CREATE INDEX IX_AlertPolicyConfiguration_IsDeleted
    ON workflow.AlertPolicyConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_AlertPolicyConfiguration_PolicyRowId_Current
    ON workflow.AlertPolicyConfiguration(PolicyRowId)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_AlertPolicyConfiguration_IsEnabled
    ON workflow.AlertPolicyConfiguration(IsEnabled);
GO

CREATE INDEX IX_AlertPolicyConfiguration_ItemType
    ON workflow.AlertPolicyConfiguration(ItemType);
GO

CREATE INDEX IX_AlertPolicyConfiguration_ScheduleId
    ON workflow.AlertPolicyConfiguration(ScheduleId);
GO

CREATE INDEX IX_AlertPolicyConfiguration_WorkflowId
    ON workflow.AlertPolicyConfiguration(WorkflowId);
GO

CREATE INDEX IX_AlertPolicyConfiguration_TenantId
    ON workflow.AlertPolicyConfiguration(TenantId);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by PolicyRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_AlertPolicyConfiguration_PolicyRowId
    ON workflow.AlertPolicyConfiguration(PolicyRowId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The Alert policy type configuration.',
    @level0type = N'SCHEMA', @level0name = N'workflow',
    @level1type = N'TABLE',  @level1name = N'AlertPolicyConfiguration';
GO
