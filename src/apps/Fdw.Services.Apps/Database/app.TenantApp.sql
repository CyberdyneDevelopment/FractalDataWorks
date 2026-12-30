-- The apps each tenant has (FDW-9996): a tenant has an app while it has a current row for it, and no other. TenantId is the tenant the list is of, so the row
-- policy shows a tenant its own list. AppId is the app's durable Id and not a RowId, because a change to the app writes a new row of app.App; the row of an
-- app that was deleted has no effect.
CREATE TABLE app.TenantApp
    (
         RowId               INT IDENTITY(1,1)  NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,AppId               UNIQUEIDENTIFIER   NOT NULL
        ,TenantId            UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId   UNIQUEIDENTIFIER   NULL
        ,IsCurrent           BIT                NOT NULL DEFAULT 1
        ,IsDeleted           BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate       DATETIMEOFFSET     NULL
        ,CreateDate          DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy            VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf    VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,ModifyDate          DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy            VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf    VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT PK_TenantApp PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_TenantApp_Id
    ON app.TenantApp(Id);
GO

CREATE INDEX IX_TenantApp_IsCurrent
    ON app.TenantApp(IsCurrent);
GO

CREATE INDEX IX_TenantApp_IsDeleted
    ON app.TenantApp(IsDeleted);
GO

CREATE UNIQUE INDEX UX_TenantApp_Tenant_App_Current
    ON app.TenantApp(TenantId, AppId)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The apps each tenant has: one row for each tenant and app.',
    @level0type = N'SCHEMA', @level0name = N'app',
    @level1type = N'TABLE',  @level1name = N'TenantApp';
GO
