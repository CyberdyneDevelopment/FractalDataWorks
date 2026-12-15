-- The OrganizationSetting domain: Id, Name, Domain and Implementation. Everything a OrganizationSetting is lives on
-- settings.OrganizationSettingConfiguration, reached through this row.
CREATE TABLE settings.OrganizationSetting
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
        ,CONSTRAINT PK_OrganizationSetting PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_OrganizationSetting_Id
    ON settings.OrganizationSetting(Id);
GO

CREATE INDEX IX_OrganizationSetting_IsCurrent
    ON settings.OrganizationSetting(IsCurrent);
GO

CREATE INDEX IX_OrganizationSetting_IsDeleted
    ON settings.OrganizationSetting(IsDeleted);
GO

CREATE INDEX IX_OrganizationSetting_Name
    ON settings.OrganizationSetting([Name]);
GO

CREATE UNIQUE INDEX UX_OrganizationSetting_Id_Current
    ON settings.OrganizationSetting(Id)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_OrganizationSetting_TenantId
    ON settings.OrganizationSetting(TenantId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The OrganizationSetting domain -- names the implementation that holds each OrganizationSetting.',
    @level0type = N'SCHEMA', @level0name = N'settings',
    @level1type = N'TABLE',  @level1name = N'OrganizationSetting';
GO
