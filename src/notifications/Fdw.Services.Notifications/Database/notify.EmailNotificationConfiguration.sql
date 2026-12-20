CREATE TABLE notify.EmailNotificationConfiguration
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,NotificationRowId   INT   NOT NULL
        ,SmtpHost            VARCHAR(200)      NOT NULL
        ,SmtpPort            INT                NOT NULL
        ,UseSsl              BIT                NOT NULL
        ,Username            VARCHAR(200)      NULL
        ,Password            VARCHAR(500)      NULL
        ,FromAddress         VARCHAR(256)      NOT NULL
        ,FromName            VARCHAR(200)      NULL
        ,ReplyToAddress      VARCHAR(200)      NULL
        ,TenantId              UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId    UNIQUEIDENTIFIER   NULL
        ,IsCurrent           BIT                NOT NULL DEFAULT 1
        ,IsDeleted           BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate       DATETIMEOFFSET     NULL
        ,CreateDate          DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy            VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf    VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate          DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy            VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf    VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_EmailNotificationConfiguration_Notification FOREIGN KEY (NotificationRowId) REFERENCES notify.Notification(RowId)
        ,CONSTRAINT PK_EmailNotificationConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by Id under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_EmailNotificationConfiguration_Id
    ON notify.EmailNotificationConfiguration(Id);
GO

CREATE INDEX IX_EmailNotificationConfiguration_IsCurrent
    ON notify.EmailNotificationConfiguration(IsCurrent);
GO

CREATE INDEX IX_EmailNotificationConfiguration_IsDeleted
    ON notify.EmailNotificationConfiguration(IsDeleted);
GO

CREATE INDEX IX_EmailNotificationConfiguration_SmtpHost
    ON notify.EmailNotificationConfiguration(SmtpHost);
GO

CREATE UNIQUE INDEX UX_EmailNotificationConfiguration_NotificationRowId_Current
    ON notify.EmailNotificationConfiguration(NotificationRowId)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_EmailNotificationConfiguration_TenantId
    ON notify.EmailNotificationConfiguration(TenantId);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by NotificationRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_EmailNotificationConfiguration_NotificationRowId
    ON notify.EmailNotificationConfiguration(NotificationRowId);
GO
