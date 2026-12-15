-- A notification rule a Notify policy sends (FDW-9493; workflow.EvaluationRuleNotification before 1.9), in the order of Ordinal. The notification rule is
-- referred to by its Id, which every version of it keeps; it is no foreign key because a notification rule is re-versioned on write (its Id is unique only
-- among current rows), so a policy that refers to one that no longer exists is refused when it is saved and fails when it acts.
CREATE TABLE workflow.NotifyPolicyRule
    (
         RowId                           INT IDENTITY(1,1) NOT NULL
        ,Id                              UNIQUEIDENTIFIER   NOT NULL
        ,NotifyPolicyConfigurationRowId  INT                NOT NULL
        ,NotificationRuleId              UNIQUEIDENTIFIER   NOT NULL
        ,Ordinal                         INT                NOT NULL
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
        ,CONSTRAINT FK_NotifyPolicyRule_NotifyPolicyConfiguration FOREIGN KEY (NotifyPolicyConfigurationRowId) REFERENCES workflow.NotifyPolicyConfiguration(RowId)
        ,CONSTRAINT CK_NotifyPolicyRule_Ordinal CHECK (Ordinal >= 1)
        ,CONSTRAINT PK_NotifyPolicyRule PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: a configuration write closes or deletes this table's rows by Id with a forced seek (WITH (FORCESEEK)); without an index a close can
-- seek on, the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_NotifyPolicyRule_Id
    ON workflow.NotifyPolicyRule(Id);
GO

CREATE INDEX IX_NotifyPolicyRule_NotifyPolicyConfigurationRowId
    ON workflow.NotifyPolicyRule(NotifyPolicyConfigurationRowId);
GO

CREATE INDEX IX_NotifyPolicyRule_IsCurrent
    ON workflow.NotifyPolicyRule(IsCurrent);
GO

CREATE INDEX IX_NotifyPolicyRule_IsDeleted
    ON workflow.NotifyPolicyRule(IsDeleted);
GO

CREATE UNIQUE INDEX UX_NotifyPolicyRule_Configuration_Ordinal_Current
    ON workflow.NotifyPolicyRule(NotifyPolicyConfigurationRowId, Ordinal)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_NotifyPolicyRule_Configuration_Rule_Current
    ON workflow.NotifyPolicyRule(NotifyPolicyConfigurationRowId, NotificationRuleId)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_NotifyPolicyRule_TenantId
    ON workflow.NotifyPolicyRule(TenantId);
GO
