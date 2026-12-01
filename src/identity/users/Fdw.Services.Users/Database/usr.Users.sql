-- The Users domain: Id, Name, Domain and Implementation, plus the fields a list of users shows
-- (Email, IsActive, CreatedAt), so a list reads this table alone and never the implementation.
-- Everything else a Users is lives on usr.UsersConfiguration, reached through this row. A list
-- field lives here and only here: the implementation carries no column for it, and reading a
-- Users stamps these values onto the implementation object.
CREATE TABLE usr.Users
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,[Name]              VARCHAR(256)      NOT NULL
        ,Domain              VARCHAR(100)      NOT NULL
        ,Implementation      VARCHAR(100)      NOT NULL
        ,Email               VARCHAR(256)      NULL
        ,IsActive            BIT                NOT NULL DEFAULT 1
        ,CreatedAt           DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,TenantId           UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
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
        ,CONSTRAINT PK_Users PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_Users_Id
    ON usr.Users(Id);
GO

CREATE INDEX IX_Users_IsCurrent
    ON usr.Users(IsCurrent);
GO

CREATE INDEX IX_Users_IsDeleted
    ON usr.Users(IsDeleted);
GO

CREATE INDEX IX_Users_Name
    ON usr.Users([Name]);
GO

CREATE UNIQUE INDEX UX_Users_Id_Current
    ON usr.Users(Id)
    WHERE IsCurrent = 1;
GO


EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The Users domain -- names the implementation that holds each Users.',
    @level0type = N'SCHEMA', @level0name = N'usr',
    @level1type = N'TABLE',  @level1name = N'Users';
GO
