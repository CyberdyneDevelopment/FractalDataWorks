-- FDW-6144 (a run that acts as a person while they are away): a stored grant a person gives, which says what runs may do as them without them present and until when. A definition a person controls, so it is
-- ConfigurationDb (pipe), versioned and under the tenant's row-level security, not a fact a run produced. A schedule points at it (sched.ScheduleConfiguration.RunGrantId); the answer requests of FDW-6142 point at it too.
CREATE TABLE pipe.RunGrant
    (
         RowId                      INT IDENTITY(1,1) NOT NULL
        -- Why an Id of its own: the configuration save and retire path versions and retires a row by ONE logical key (Id), and what a consumer stores is that Id.
        ,Id                         UNIQUEIDENTIFIER   NOT NULL
        -- The person the runs act as: the signed-in caller who issued the grant, read from their token and never from a request.
        ,PersonId                   UNIQUEIDENTIFIER   NOT NULL
        -- When the grant ends, stated by the person who gave it; no end is assumed. A grant that has ended allows nothing.
        ,ExpiresAt                  DATETIMEOFFSET     NOT NULL
        ,TenantId                   UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId          UNIQUEIDENTIFIER   NULL
        ,IsCurrent                  BIT                NOT NULL DEFAULT 1
        -- A revoked grant is a retired one: the row stays, so a read can say it was revoked and not that it never was.
        ,IsDeleted                  BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate              DATETIMEOFFSET     NULL
        ,CreateDate                 DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                   VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf           VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,ModifyDate                 DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                   VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf           VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT PK_RunGrant PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE UNIQUE INDEX UX_RunGrant_Id_Current
    ON pipe.RunGrant(Id)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_RunGrant_PersonId
    ON pipe.RunGrant(PersonId)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_RunGrant_TenantId
    ON pipe.RunGrant(TenantId);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by Id with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_RunGrant_Id
    ON pipe.RunGrant(Id);
GO

EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'FDW-6144: a grant a person gives that says what runs may do as them while they are away (pipe.RunGrantPermission) and until when (ExpiresAt). The person is the caller who issued it. Revoking retires the row. A schedule (sched.ScheduleConfiguration.RunGrantId) and an answer request point at it by Id.',
    @level0type = N'SCHEMA', @level0name = N'pipe', @level1type = N'TABLE', @level1name = N'RunGrant';
GO
