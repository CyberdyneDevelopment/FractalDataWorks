-- The RoleSetting domain: Id, Name, Domain and Implementation. Everything a RoleSetting is lives on
-- settings.RoleSettingConfiguration, reached through this row.
CREATE TABLE settings.RoleSetting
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
        ,CONSTRAINT PK_RoleSetting PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_RoleSetting_Id
    ON settings.RoleSetting(Id);
GO

CREATE INDEX IX_RoleSetting_IsCurrent
    ON settings.RoleSetting(IsCurrent);
GO

CREATE INDEX IX_RoleSetting_IsDeleted
    ON settings.RoleSetting(IsDeleted);
GO

CREATE INDEX IX_RoleSetting_Name
    ON settings.RoleSetting([Name]);
GO

CREATE UNIQUE INDEX UX_RoleSetting_Id_Current
    ON settings.RoleSetting(Id)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_RoleSetting_TenantId
    ON settings.RoleSetting(TenantId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The RoleSetting domain -- names the implementation that holds each RoleSetting.',
    @level0type = N'SCHEMA', @level0name = N'settings',
    @level1type = N'TABLE',  @level1name = N'RoleSetting';
GO
