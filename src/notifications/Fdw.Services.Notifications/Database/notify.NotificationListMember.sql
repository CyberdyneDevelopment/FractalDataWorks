CREATE TABLE notify.NotificationListMember
    (
    -- No value below has a DEFAULT (FDW-3580): a row states each one, and the store assumes none; a write that leaves one out fails.
         RowId                   INT IDENTITY(1,1) NOT NULL
        ,NotificationListId      UNIQUEIDENTIFIER   NOT NULL
        ,Id                      UNIQUEIDENTIFIER   NOT NULL
        ,[Name]                  VARCHAR(200)      NOT NULL
        ,Recipient               VARCHAR(500)      NOT NULL
        ,RecipientType           VARCHAR(50)       NOT NULL
        ,DisplayName             VARCHAR(200)      NULL
        ,IsEnabled               BIT                NOT NULL
        ,Ordinal                 INT                NOT NULL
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
        ,CONSTRAINT PK_NotificationListMember PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: a configuration write closes or deletes this table's rows by Id with a forced seek (WITH (FORCESEEK)); without an index a close can
-- seek on, the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_NotificationListMember_Id
    ON notify.NotificationListMember(Id);
GO

CREATE INDEX IX_NotificationListMember_NotificationListId
    ON notify.NotificationListMember(NotificationListId);
GO

CREATE INDEX IX_NotificationListMember_IsCurrent
    ON notify.NotificationListMember(IsCurrent);
GO

CREATE INDEX IX_NotificationListMember_IsDeleted
    ON notify.NotificationListMember(IsDeleted);
GO

CREATE INDEX IX_NotificationListMember_RecipientType
    ON notify.NotificationListMember(RecipientType);
GO

CREATE INDEX IX_NotificationListMember_TenantId
    ON notify.NotificationListMember(TenantId);
GO

-- FDW-4239: the column holds the Id of notify.NotificationList, not its RowId (the RowId column and its FOREIGN KEY are gone). No FOREIGN KEY:
-- that Id is unique only through a filtered index, which a foreign key cannot reference. The property is how the datastore generator
-- declares that the referenced row owns this one (DATASTORE-REPRESENTATION.md).
EXEC sys.sp_addextendedproperty @name = N'FdwOwner', @value = N'notify.NotificationList',
    @level0type = N'SCHEMA', @level0name = N'notify',
    @level1type = N'TABLE',  @level1name = N'NotificationListMember',
    @level2type = N'COLUMN', @level2name = N'NotificationListId';
GO
