-- FDW-6144: one permission a run grant allows (the grant's list: what runs may do as the person while they are away). A child of pipe.RunGrant, written through the configuration save path with the grant.
CREATE TABLE pipe.RunGrantPermission
    (
         RowId                      INT IDENTITY(1,1) NOT NULL
        ,Id                         UNIQUEIDENTIFIER   NOT NULL
        -- Why GrantId has no foreign key: a grant is versioned (its Id repeats across versions), so no key can point at it. A permission is read only for a grant that was found.
        ,GrantId                    UNIQUEIDENTIFIER   NOT NULL
        ,Permission                 NVARCHAR(200)      NOT NULL
        ,TenantId                   UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId          UNIQUEIDENTIFIER   NULL
        ,IsCurrent                  BIT                NOT NULL DEFAULT 1
        ,IsDeleted                  BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate              DATETIMEOFFSET     NULL
        ,CreateDate                 DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                   VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf           VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,ModifyDate                 DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                   VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf           VARCHAR(128)       NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT PK_RunGrantPermission PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE UNIQUE INDEX UX_RunGrantPermission_Id_Current
    ON pipe.RunGrantPermission(Id)
    WHERE IsCurrent = 1;
GO

-- One grant allows a permission once.
CREATE UNIQUE INDEX UX_RunGrantPermission_Grant_Permission_Current
    ON pipe.RunGrantPermission(GrantId, Permission)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_RunGrantPermission_TenantId
    ON pipe.RunGrantPermission(TenantId);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by Id with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_RunGrantPermission_Id
    ON pipe.RunGrantPermission(Id);
GO

EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'FDW-6144: one permission a run grant (pipe.RunGrant) allows. A run that acts under the grant may hold no permission that is not here.',
    @level0type = N'SCHEMA', @level0name = N'pipe', @level1type = N'TABLE', @level1name = N'RunGrantPermission';
GO
