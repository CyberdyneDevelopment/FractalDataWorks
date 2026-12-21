-- The Users implementation: what a Users carries beyond the fields a list shows. Reached only
-- through its domain row -- UsersRowId is the foreign key to the domain row; the implementation
-- carries no Id of its own. Email, IsActive and CreatedAt are list fields and live on usr.Users.
-- AudienceTenantId (FDW-8366) is the tenant the user serves, apart from the tenant it acts in: its
-- credentials carry it as the audience claim, and it scopes no row. NULL states no audience.
-- It is the last column on purpose: anywhere else, an in-place publish rebuilds this table (run u493), and a
-- rebuild copies the rows under the table's row-level security filter.
CREATE TABLE usr.UsersConfiguration
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,UsersRowId                 INT                NOT NULL
        ,Username                   VARCHAR(200)      NOT NULL
        ,MustChangePasswordOnLogin  BIT                NOT NULL DEFAULT 0
        ,LastPasswordChangedAt      DATETIMEOFFSET     NULL
        ,Salt                       VARCHAR(256)      NULL
        ,AlgorithmName              VARCHAR(100)      NULL
        ,FailedLoginCount           INT                NOT NULL DEFAULT 0
        ,LockoutEnd                 DATETIMEOFFSET     NULL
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
        ,AudienceTenantId           UNIQUEIDENTIFIER   NULL
        ,CONSTRAINT FK_UsersConfiguration_Users FOREIGN KEY (UsersRowId) REFERENCES usr.Users(RowId)
        ,CONSTRAINT PK_UsersConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_UsersConfiguration_IsCurrent
    ON usr.UsersConfiguration(IsCurrent);
GO

CREATE INDEX IX_UsersConfiguration_IsDeleted
    ON usr.UsersConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_UsersConfiguration_UsersRowId_Current
    ON usr.UsersConfiguration(UsersRowId)
    WHERE IsCurrent = 1;
GO

CREATE UNIQUE INDEX UX_UsersConfiguration_Username_Current
    ON usr.UsersConfiguration(Username)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by UsersRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_UsersConfiguration_UsersRowId
    ON usr.UsersConfiguration(UsersRowId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The Users configuration.',
    @level0type = N'SCHEMA', @level0name = N'usr',
    @level1type = N'TABLE',  @level1name = N'UsersConfiguration';
GO
