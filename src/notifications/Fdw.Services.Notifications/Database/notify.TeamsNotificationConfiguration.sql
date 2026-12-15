CREATE TABLE notify.TeamsNotificationConfiguration
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER  NOT NULL
        ,NotificationRowId   INT               NOT NULL
        ,DefaultWebhookUrl   VARCHAR(1000)     NULL
        ,TimeoutSeconds      INT               NOT NULL
        ,UseAdaptiveCards    BIT               NOT NULL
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
        ,CONSTRAINT FK_TeamsNotificationConfiguration_Notification FOREIGN KEY (NotificationRowId) REFERENCES notify.Notification(RowId)
        ,CONSTRAINT PK_TeamsNotificationConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: the configuration providers read this table by NotificationRowId under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_TeamsNotificationConfiguration_NotificationRowId
    ON notify.TeamsNotificationConfiguration(NotificationRowId);
GO

-- FDW-9487: the configuration providers read this table by Id under the row filter predicate; without an index leading with it every such read
-- scans the table (scripts/read-key-index-check.py).
CREATE INDEX IX_TeamsNotificationConfiguration_Id
    ON notify.TeamsNotificationConfiguration(Id);
GO

CREATE INDEX IX_TeamsNotificationConfiguration_IsCurrent ON notify.TeamsNotificationConfiguration(IsCurrent);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The Teams implementation of the notification domain.',
    @level0type = N'SCHEMA', @level0name = N'notify',
    @level1type = N'TABLE',  @level1name = N'TeamsNotificationConfiguration';
GO
