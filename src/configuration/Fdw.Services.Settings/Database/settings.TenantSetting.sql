-- The TenantSetting domain: Id, Name, Domain and Implementation. Everything a TenantSetting is lives on
-- settings.TenantSettingConfiguration, reached through this row.
CREATE TABLE settings.TenantSetting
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
        ,CONSTRAINT PK_TenantSetting PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_TenantSetting_Id
    ON settings.TenantSetting(Id);
GO

CREATE INDEX IX_TenantSetting_IsCurrent
    ON settings.TenantSetting(IsCurrent);
GO

CREATE INDEX IX_TenantSetting_IsDeleted
    ON settings.TenantSetting(IsDeleted);
GO

CREATE INDEX IX_TenantSetting_Name
    ON settings.TenantSetting([Name]);
GO

CREATE UNIQUE INDEX UX_TenantSetting_Id_Current
    ON settings.TenantSetting(Id)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_TenantSetting_TenantId
    ON settings.TenantSetting(TenantId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The TenantSetting domain -- names the implementation that holds each TenantSetting.',
    @level0type = N'SCHEMA', @level0name = N'settings',
    @level1type = N'TABLE',  @level1name = N'TenantSetting';
GO
