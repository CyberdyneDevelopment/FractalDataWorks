CREATE TABLE usr.UserRoles
    (
         RowId              INT IDENTITY(1,1) NOT NULL
        ,Id                 UNIQUEIDENTIFIER   NOT NULL
        ,UserId             UNIQUEIDENTIFIER   NOT NULL
        ,[Role]             VARCHAR(100)      NOT NULL
        ,TenantId              UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId    UNIQUEIDENTIFIER   NULL
        ,IsCurrent          BIT                NOT NULL DEFAULT 1
        ,IsDeleted          BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate      DATETIMEOFFSET     NULL
        ,CreateDate         DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy           VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf   VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate         DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy           VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf   VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT PK_UserRoles PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_UserRoles_UserId
    ON usr.UserRoles(UserId);
GO

CREATE INDEX IX_UserRoles_IsCurrent
    ON usr.UserRoles(IsCurrent);
GO

CREATE INDEX IX_UserRoles_IsDeleted
    ON usr.UserRoles(IsDeleted);
GO

CREATE UNIQUE INDEX UX_UserRoles_Id_Current
    ON usr.UserRoles(Id)
    WHERE IsCurrent = 1;
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by Id with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_UserRoles_Id
    ON usr.UserRoles(Id);
GO
