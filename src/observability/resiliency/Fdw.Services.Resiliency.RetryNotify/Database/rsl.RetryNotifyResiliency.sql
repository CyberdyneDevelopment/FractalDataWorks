CREATE TABLE rsl.RetryNotifyResiliency
    (
         RowId                    INT IDENTITY(1,1) NOT NULL
        ,Id                       UNIQUEIDENTIFIER   NOT NULL
        ,ResiliencyPolicyRowId    INT   NOT NULL
        ,MaxRetries               INT                NOT NULL
        -- Why: BackoffKind values are Exponential, Fixed, Random — resolved via application layer.
        ,BackoffKind              VARCHAR(50)       NOT NULL
        ,BaseDelayMs              INT                NOT NULL
        -- Why: the longest wait between attempts is part of the policy its definer states; the strategy held 30000 in code (FDW-3931).
        ,MaxDelayMs               INT                NOT NULL
        -- Why: NotificationTargetId references the notify.Notification.Id or a notification target config.
        ,NotificationTargetId     UNIQUEIDENTIFIER   NOT NULL
        ,IsCurrent                BIT                NOT NULL DEFAULT 1
        ,IsDeleted                BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate            DATETIMEOFFSET     NULL
        ,CreateDate               DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                 VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf         VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate               DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                 VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf         VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_RetryNotifyResiliency_ResiliencyPolicy FOREIGN KEY (ResiliencyPolicyRowId) REFERENCES rsl.ResiliencyPolicy(RowId)
        ,CONSTRAINT PK_RetryNotifyResiliency PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_RetryNotifyResiliency_Id
    ON rsl.RetryNotifyResiliency(Id);
GO

CREATE INDEX IX_RetryNotifyResiliency_ResiliencyPolicyRowId
    ON rsl.RetryNotifyResiliency(ResiliencyPolicyRowId);
GO

CREATE INDEX IX_RetryNotifyResiliency_IsCurrent
    ON rsl.RetryNotifyResiliency(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE UNIQUE INDEX UX_RetryNotifyResiliency_Id_Current
    ON rsl.RetryNotifyResiliency(Id)
    WHERE IsCurrent = 1;
GO
