-- One level of an Alert policy (FDW-9493; workflow.EscalationLevel before 1.9): after how long, on which channel and at what severity the alert is raised.
CREATE TABLE workflow.AlertPolicyLevel
    (
         RowId                   INT IDENTITY(1,1) NOT NULL
        ,AlertPolicyConfigurationRowId   INT   NOT NULL
        ,Id                      UNIQUEIDENTIFIER   NOT NULL
        ,[Level]                 INT                NOT NULL
        ,DelayMinutes            INT                NOT NULL
        ,NotificationChannel     VARCHAR(50)       NOT NULL
        ,Template                VARCHAR(100)      NULL
        ,Severity                VARCHAR(50)       NOT NULL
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
        ,[Name]                  VARCHAR(200)      NOT NULL
        ,CONSTRAINT FK_AlertPolicyLevel_AlertPolicyConfiguration FOREIGN KEY (AlertPolicyConfigurationRowId) REFERENCES workflow.AlertPolicyConfiguration(RowId)
        ,CONSTRAINT PK_AlertPolicyLevel PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: a configuration write closes or deletes this table's rows by Id with a forced seek (WITH (FORCESEEK)); without an index a close can
-- seek on, the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_AlertPolicyLevel_Id
    ON workflow.AlertPolicyLevel(Id);
GO

CREATE INDEX IX_AlertPolicyLevel_AlertPolicyConfigurationRowId
    ON workflow.AlertPolicyLevel(AlertPolicyConfigurationRowId);
GO

CREATE INDEX IX_AlertPolicyLevel_IsCurrent
    ON workflow.AlertPolicyLevel(IsCurrent);
GO

CREATE INDEX IX_AlertPolicyLevel_IsDeleted
    ON workflow.AlertPolicyLevel(IsDeleted);
GO

CREATE INDEX IX_AlertPolicyLevel_Level
    ON workflow.AlertPolicyLevel([Level]);
GO

CREATE INDEX IX_AlertPolicyLevel_NotificationChannel
    ON workflow.AlertPolicyLevel(NotificationChannel);
GO

CREATE INDEX IX_AlertPolicyLevel_TenantId
    ON workflow.AlertPolicyLevel(TenantId);
GO
