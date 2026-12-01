CREATE TABLE notify.UserNotificationPreference
    (
    -- No value below has a DEFAULT (FDW-3580): a row states each one, and the store assumes none; a write that leaves one out fails.
         RowId              INT IDENTITY(1,1) NOT NULL
        ,UserId             UNIQUEIDENTIFIER   NOT NULL
        ,NotificationType   VARCHAR(100)      NOT NULL
        ,Channel            VARCHAR(50)       NOT NULL
        ,IsEnabled          BIT                NOT NULL
        ,TenantId              UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId    UNIQUEIDENTIFIER   NULL
        ,IsCurrent          BIT                NOT NULL DEFAULT 1
        ,IsDeleted          BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate      DATETIMEOFFSET     NULL
        ,CreateDate         DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy           VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf   VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate         DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy           VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf   VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT PK_UserNotificationPreference PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_UserNotificationPreference_UserId
    ON notify.UserNotificationPreference(UserId);
GO

CREATE INDEX IX_UserNotificationPreference_IsCurrent
    ON notify.UserNotificationPreference(IsCurrent);
GO

CREATE INDEX IX_UserNotificationPreference_IsDeleted
    ON notify.UserNotificationPreference(IsDeleted);
GO

CREATE INDEX IX_UserNotificationPreference_NotificationType
    ON notify.UserNotificationPreference(NotificationType);
GO

CREATE INDEX IX_UserNotificationPreference_Channel
    ON notify.UserNotificationPreference(Channel);
GO

CREATE UNIQUE INDEX UX_UserNotificationPreference_User_Type_Channel_Current
    ON notify.UserNotificationPreference(UserId, NotificationType, Channel)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_UserNotificationPreference_TenantId
    ON notify.UserNotificationPreference(TenantId);
GO
