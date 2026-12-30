-- Why: UserSecurityStamp is a version-on-write revocation nonce table.
-- Keeping it separate from usr.Users preserves the Users table convention (bumping a user's
-- stamp no longer requires touching the full user row or risking a column collision with the
-- Users audit trail). Each bump inserts a new current row with a new Stamp; prior rows are
-- marked IsCurrent=0. The JWT perm_version claim carries the Stamp value; OnTokenValidated
-- rejects the token when the stored current Stamp differs.
CREATE TABLE usr.UserSecurityStamp
    (
         RowId              INT IDENTITY(1,1) NOT NULL
        ,Id                 UNIQUEIDENTIFIER   NOT NULL
        -- Why: UserId FK → usr.Users.Id (logical key, not RowId) so the relationship
        -- survives version-on-write cycles on the Users side.
        ,UserId             UNIQUEIDENTIFIER   NOT NULL
        -- Why: newid() (random, not sequential) so stamp values are unpredictable and
        -- cannot be guessed by an attacker who knows the previous stamp.
        ,Stamp              UNIQUEIDENTIFIER   NOT NULL DEFAULT (newid())
        ,IsCurrent          BIT                NOT NULL DEFAULT 1
        ,IsDeleted          BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate      DATETIMEOFFSET     NULL
        ,CreateDate         DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy           VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf   VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate         DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy           VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf   VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT PK_UserSecurityStamp PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_UserSecurityStamp_UserId
    ON usr.UserSecurityStamp(UserId);
GO

CREATE INDEX IX_UserSecurityStamp_IsCurrent
    ON usr.UserSecurityStamp(IsCurrent);
GO

CREATE INDEX IX_UserSecurityStamp_IsDeleted
    ON usr.UserSecurityStamp(IsDeleted);
GO

-- Why: Filtered unique index ensures exactly one current stamp per user at all times.
-- A bump that fails to mark the prior row not-current will be caught here before commit.
CREATE UNIQUE INDEX UX_UserSecurityStamp_UserId_Current
    ON usr.UserSecurityStamp(UserId)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by Id with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_UserSecurityStamp_Id
    ON usr.UserSecurityStamp(Id);
GO
