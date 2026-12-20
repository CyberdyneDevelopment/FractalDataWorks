CREATE TABLE notify.ConsoleNotificationConfiguration
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,NotificationRowId   INT   NOT NULL
        ,LogLevel            VARCHAR(50)       NOT NULL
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
        ,CONSTRAINT FK_ConsoleNotificationConfiguration_Notification FOREIGN KEY (NotificationRowId) REFERENCES notify.Notification(RowId)
        ,CONSTRAINT PK_ConsoleNotificationConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by Id under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_ConsoleNotificationConfiguration_Id
    ON notify.ConsoleNotificationConfiguration(Id);
GO

CREATE INDEX IX_ConsoleNotificationConfiguration_IsCurrent
    ON notify.ConsoleNotificationConfiguration(IsCurrent);
GO

CREATE INDEX IX_ConsoleNotificationConfiguration_IsDeleted
    ON notify.ConsoleNotificationConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_ConsoleNotificationConfiguration_NotificationRowId_Current
    ON notify.ConsoleNotificationConfiguration(NotificationRowId)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_ConsoleNotificationConfiguration_TenantId
    ON notify.ConsoleNotificationConfiguration(TenantId);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by NotificationRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_ConsoleNotificationConfiguration_NotificationRowId
    ON notify.ConsoleNotificationConfiguration(NotificationRowId);
GO
