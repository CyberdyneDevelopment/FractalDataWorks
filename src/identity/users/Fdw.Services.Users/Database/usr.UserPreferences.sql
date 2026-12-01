-- The UserPreferences domain: Id, Name, Domain and Implementation. Everything a UserPreferences is lives on
-- usr.UserPreferencesConfiguration, reached through this row.
CREATE TABLE usr.UserPreferences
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
        ,CONSTRAINT PK_UserPreferences PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_UserPreferences_Id
    ON usr.UserPreferences(Id);
GO

CREATE INDEX IX_UserPreferences_IsCurrent
    ON usr.UserPreferences(IsCurrent);
GO

CREATE INDEX IX_UserPreferences_IsDeleted
    ON usr.UserPreferences(IsDeleted);
GO

CREATE INDEX IX_UserPreferences_Name
    ON usr.UserPreferences([Name]);
GO

CREATE UNIQUE INDEX UX_UserPreferences_Id_Current
    ON usr.UserPreferences(Id)
    WHERE IsCurrent = 1;
GO


EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The UserPreferences domain -- names the implementation that holds each UserPreferences.',
    @level0type = N'SCHEMA', @level0name = N'usr',
    @level1type = N'TABLE',  @level1name = N'UserPreferences';
GO
