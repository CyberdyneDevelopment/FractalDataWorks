-- A service an app is made of (FDW-9971), in the order the app lists them. ServiceName is the name of an option of the AppServices type collection. It has
-- no CHECK: the set is the one the host's packages declare, which the database cannot know. The service itself is not here, so retiring a row takes the
-- service out of the app and does nothing to the service.
CREATE TABLE app.AppService
    (
         RowId               INT IDENTITY(1,1)  NOT NULL
        ,AppConfigurationRowId  INT             NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,ServiceName         VARCHAR(100)       NOT NULL
        ,Ordinal             INT                NOT NULL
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
        ,CONSTRAINT FK_AppService_AppConfiguration FOREIGN KEY (AppConfigurationRowId) REFERENCES app.AppConfiguration(RowId)
        ,CONSTRAINT PK_AppService PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: a configuration write closes or deletes this table's rows by Id with a forced seek; without an index a close can seek on, the write fails.
CREATE INDEX IX_AppService_Id
    ON app.AppService(Id);
GO

CREATE INDEX IX_AppService_AppConfigurationRowId
    ON app.AppService(AppConfigurationRowId);
GO

CREATE INDEX IX_AppService_IsCurrent
    ON app.AppService(IsCurrent);
GO

CREATE INDEX IX_AppService_IsDeleted
    ON app.AppService(IsDeleted);
GO

CREATE INDEX IX_AppService_TenantId
    ON app.AppService(TenantId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The services an app is made of, in the order the app lists them.',
    @level0type = N'SCHEMA', @level0name = N'app',
    @level1type = N'TABLE',  @level1name = N'AppService';
GO
