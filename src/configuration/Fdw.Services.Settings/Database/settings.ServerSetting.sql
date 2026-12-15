-- The ServerSetting domain: one row per configured server setting, naming the implementation
-- that holds its value. Id, Name, Domain and Implementation, and nothing else of its own --
-- the value, its type and its bounds live on settings.ServerSettingConfiguration.
CREATE TABLE settings.ServerSetting
    (
         RowId              INT IDENTITY(1,1) NOT NULL
        ,Id                 UNIQUEIDENTIFIER   NOT NULL
        ,[Name]             VARCHAR(256)      NOT NULL
        ,Domain             VARCHAR(100)      NOT NULL
        ,Implementation     VARCHAR(100)      NOT NULL
        ,TenantId           UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId  UNIQUEIDENTIFIER   NULL
        ,IsCurrent          BIT                NOT NULL DEFAULT 1
        ,IsDeleted          BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate      DATETIMEOFFSET     NULL
        ,CreateDate         DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy           VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf   VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate         DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy           VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf   VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT PK_ServerSetting PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_ServerSetting_Id
    ON settings.ServerSetting(Id);
GO

CREATE INDEX IX_ServerSetting_IsCurrent
    ON settings.ServerSetting(IsCurrent);
GO

CREATE INDEX IX_ServerSetting_IsDeleted
    ON settings.ServerSetting(IsDeleted);
GO

CREATE INDEX IX_ServerSetting_Name
    ON settings.ServerSetting([Name]);
GO

CREATE UNIQUE INDEX UX_ServerSetting_Id_Current
    ON settings.ServerSetting(Id)
    WHERE IsCurrent = 1;
GO

CREATE UNIQUE INDEX UX_ServerSetting_Name_Current
    ON settings.ServerSetting([Name])
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The ServerSetting domain -- one configured server setting, naming the implementation that holds its value.',
    @level0type = N'SCHEMA', @level0name = N'settings',
    @level1type = N'TABLE',  @level1name = N'ServerSetting';
GO
