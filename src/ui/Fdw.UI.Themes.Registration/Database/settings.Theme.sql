-- The Theme domain: Id, Name, Domain and Implementation. Everything a Theme is lives on
-- settings.ThemeConfiguration, reached through this row.
CREATE TABLE settings.Theme
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,[Name]              VARCHAR(256)      NOT NULL
        ,Domain              VARCHAR(100)      NOT NULL
        ,Implementation      VARCHAR(100)      NOT NULL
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
        ,CONSTRAINT PK_Theme PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_Theme_Id
    ON settings.Theme(Id);
GO

CREATE INDEX IX_Theme_IsCurrent
    ON settings.Theme(IsCurrent);
GO

CREATE INDEX IX_Theme_IsDeleted
    ON settings.Theme(IsDeleted);
GO

CREATE UNIQUE INDEX UX_Theme_Name_Tenant_Current
    ON settings.Theme([Name], TenantId)
    WHERE TenantId IS NOT NULL AND IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_Theme_Name_Global_Current
    ON settings.Theme([Name])
    WHERE TenantId IS NULL AND IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_Theme_Id_Current
    ON settings.Theme(Id)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_Theme_TenantId
    ON settings.Theme(TenantId)
    WHERE TenantId IS NOT NULL;
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The Theme domain -- names the implementation that holds each Theme.',
    @level0type = N'SCHEMA', @level0name = N'settings',
    @level1type = N'TABLE',  @level1name = N'Theme';
GO
