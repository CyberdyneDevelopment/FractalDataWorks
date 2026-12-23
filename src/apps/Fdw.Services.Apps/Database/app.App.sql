-- The App domain (FDW-9971): Id, Name, Domain and Implementation, plus Slug, which a list of apps shows and an address uses. Implementation is the
-- app type the app is made from. The slug lives here and only here: reading an app stamps it onto its implementation, and saving one whose value
-- differs writes a new version of this row. A name and a slug are each unique among current rows in their tenant.
CREATE TABLE app.App
    (
         RowId               INT IDENTITY(1,1)  NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,[Name]              VARCHAR(256)       NOT NULL
        ,Domain              VARCHAR(100)       NOT NULL
        ,Implementation      VARCHAR(100)       NOT NULL
        ,Slug                VARCHAR(100)       NOT NULL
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
        ,CONSTRAINT PK_App PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_App_Id
    ON app.App(Id);
GO

CREATE INDEX IX_App_IsCurrent
    ON app.App(IsCurrent);
GO

CREATE INDEX IX_App_IsDeleted
    ON app.App(IsDeleted);
GO

CREATE UNIQUE INDEX UX_App_Name_Tenant_Current
    ON app.App([Name], TenantId)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_App_Slug_Tenant_Current
    ON app.App(Slug, TenantId)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_App_Id_Current
    ON app.App(Id)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_App_TenantId
    ON app.App(TenantId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The App domain -- the applications that are available: the name and slug of each app, and the app type it is made from.',
    @level0type = N'SCHEMA', @level0name = N'app',
    @level1type = N'TABLE',  @level1name = N'App';
GO
