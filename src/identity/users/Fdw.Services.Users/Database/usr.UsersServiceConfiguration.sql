-- The UsersService implementation: everything a UsersService carries. Reached only through its domain row --
-- UsersServiceRowId is the foreign key to the domain row; the implementation carries no Id of its own.
CREATE TABLE usr.UsersServiceConfiguration
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,UsersServiceRowId       INT                NOT NULL
        ,CredentialServiceName   VARCHAR(200)  NULL
        ,PasswordHashAlgorithm   VARCHAR(100)  NOT NULL
        ,PasswordMaxAgeDays      INT           NOT NULL
        ,MaxFailedLoginAttempts  INT           NOT NULL
        ,LockoutDurationMinutes  INT           NOT NULL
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
        ,CONSTRAINT FK_UsersServiceConfiguration_UsersService FOREIGN KEY (UsersServiceRowId) REFERENCES usr.UsersService(RowId)
        ,CONSTRAINT PK_UsersServiceConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_UsersServiceConfiguration_IsCurrent
    ON usr.UsersServiceConfiguration(IsCurrent);
GO

CREATE INDEX IX_UsersServiceConfiguration_IsDeleted
    ON usr.UsersServiceConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_UsersServiceConfiguration_UsersServiceRowId_Current
    ON usr.UsersServiceConfiguration(UsersServiceRowId)
    WHERE IsCurrent = 1;
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by UsersServiceRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_UsersServiceConfiguration_UsersServiceRowId
    ON usr.UsersServiceConfiguration(UsersServiceRowId);
GO


EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'How the users domain is configured: which credential service it resolves through, and the password policy it enforces.',
    @level0type = N'SCHEMA', @level0name = N'usr',
    @level1type = N'TABLE',  @level1name = N'UsersServiceConfiguration';
GO
