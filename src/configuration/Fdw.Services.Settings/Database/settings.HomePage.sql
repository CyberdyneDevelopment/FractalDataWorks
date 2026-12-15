-- The HomePage domain: Id, Name, Domain and Implementation. Everything a HomePage is lives on
-- settings.HomePageConfiguration, reached through this row.
CREATE TABLE settings.HomePage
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
        ,CONSTRAINT PK_HomePage PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_HomePage_Id
    ON settings.HomePage(Id);
GO

CREATE INDEX IX_HomePage_IsCurrent
    ON settings.HomePage(IsCurrent);
GO

CREATE INDEX IX_HomePage_IsDeleted
    ON settings.HomePage(IsDeleted);
GO

CREATE INDEX IX_HomePage_Name
    ON settings.HomePage([Name]);
GO

CREATE UNIQUE INDEX UX_HomePage_Id_Current
    ON settings.HomePage(Id)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_HomePage_TenantId
    ON settings.HomePage(TenantId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The HomePage domain -- names the implementation that holds each HomePage.',
    @level0type = N'SCHEMA', @level0name = N'settings',
    @level1type = N'TABLE',  @level1name = N'HomePage';
GO
