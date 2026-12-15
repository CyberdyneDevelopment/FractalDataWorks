CREATE TABLE notify.NotificationList
    (
    -- No value below has a DEFAULT (FDW-3580): a row states each one, and the store assumes none; a write that leaves one out fails.
         RowId              INT IDENTITY(1,1) NOT NULL
        ,Id                 UNIQUEIDENTIFIER   NOT NULL
        ,[Name]             VARCHAR(200)      NOT NULL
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
        ,CONSTRAINT PK_NotificationList PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_NotificationList_Id
    ON notify.NotificationList(Id);
GO

CREATE INDEX IX_NotificationList_IsCurrent
    ON notify.NotificationList(IsCurrent);
GO

CREATE INDEX IX_NotificationList_IsDeleted
    ON notify.NotificationList(IsDeleted);
GO

CREATE INDEX IX_NotificationList_Name
    ON notify.NotificationList([Name]);
GO

CREATE UNIQUE INDEX UX_NotificationList_Id_Current
    ON notify.NotificationList(Id)
    WHERE IsCurrent = 1;
GO

CREATE UNIQUE INDEX UX_NotificationList_Name_Tenant_Current
    ON notify.NotificationList([Name], TenantId)
    WHERE TenantId IS NOT NULL AND IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_NotificationList_Name_Global_Current
    ON notify.NotificationList([Name])
    WHERE TenantId IS NULL AND IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_NotificationList_TenantId
    ON notify.NotificationList(TenantId);
GO
