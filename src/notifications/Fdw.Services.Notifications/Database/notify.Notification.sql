CREATE TABLE notify.Notification
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,[Name]              VARCHAR(256)       NOT NULL
        ,Domain              VARCHAR(100)       NOT NULL
        ,Implementation      VARCHAR(100)       NOT NULL
        ,IsEnabled           BIT                NOT NULL
        ,SecretManagerName   VARCHAR(256)      NULL
        ,SecretKeyName       VARCHAR(256)      NULL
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
        ,SecretReferenceStatedBy UNIQUEIDENTIFIER NULL
        ,CONSTRAINT PK_Notification PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_Notification_Id
    ON notify.Notification(Id);
GO

CREATE INDEX IX_Notification_IsCurrent
    ON notify.Notification(IsCurrent);
GO

CREATE INDEX IX_Notification_IsDeleted
    ON notify.Notification(IsDeleted);
GO

CREATE INDEX IX_Notification_Name
    ON notify.Notification([Name]);
GO

CREATE UNIQUE INDEX UX_Notification_Id_Current
    ON notify.Notification(Id)
    WHERE IsCurrent = 1;
GO

CREATE UNIQUE INDEX UX_Notification_Name_Tenant_Current
    ON notify.Notification([Name], TenantId)
    WHERE TenantId IS NOT NULL AND IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_Notification_Name_Global_Current
    ON notify.Notification([Name])
    WHERE TenantId IS NULL AND IsCurrent = 1 AND IsDeleted = 0;
GO

-- One shared row of a name (FDW-10935): a tenant without its own row reads the shared one, and nothing orders two. The global and default tenant.
CREATE UNIQUE INDEX UX_Notification_Name_Shared_Current
    ON notify.Notification([Name])
    WHERE TenantId IN ('FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF', 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE') AND IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_Notification_TenantId
    ON notify.Notification(TenantId);
GO
