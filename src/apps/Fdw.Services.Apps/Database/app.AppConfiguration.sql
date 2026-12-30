-- The implementation of every app type (FDW-9971): the name a person sees. All app types keep their rows here, because an app type adds no field of its
-- own. Reached only through its domain row -- AppRowId is the foreign key to it.
CREATE TABLE app.AppConfiguration
    (
         RowId               INT IDENTITY(1,1)  NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,AppRowId            INT                NOT NULL
        ,DisplayName         NVARCHAR(200)      NOT NULL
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
        ,CONSTRAINT FK_AppConfiguration_App FOREIGN KEY (AppRowId) REFERENCES app.App(RowId)
        ,CONSTRAINT PK_AppConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_AppConfiguration_Id
    ON app.AppConfiguration(Id);
GO

CREATE INDEX IX_AppConfiguration_IsCurrent
    ON app.AppConfiguration(IsCurrent);
GO

CREATE INDEX IX_AppConfiguration_IsDeleted
    ON app.AppConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_AppConfiguration_AppRowId_Current
    ON app.AppConfiguration(AppRowId)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_AppConfiguration_TenantId
    ON app.AppConfiguration(TenantId);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by AppRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_AppConfiguration_AppRowId
    ON app.AppConfiguration(AppRowId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'What an app is, beyond its domain row: the name a person sees.',
    @level0type = N'SCHEMA', @level0name = N'app',
    @level1type = N'TABLE',  @level1name = N'AppConfiguration';
GO
