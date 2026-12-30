CREATE TABLE settings.SessionState
    (
         RowId              INT IDENTITY(1,1) NOT NULL
        ,Id                 UNIQUEIDENTIFIER   NOT NULL
        ,UserId             UNIQUEIDENTIFIER   NOT NULL
        ,StateKey           VARCHAR(512)      NOT NULL
        ,StateValue         VARCHAR(MAX)      NOT NULL
        ,CreatedAt          DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,UpdatedAt          DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ExpiresAt          DATETIMEOFFSET     NULL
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
        ,CONSTRAINT PK_SessionState PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_SessionState_Id
    ON settings.SessionState(Id);
GO

CREATE INDEX IX_SessionState_IsCurrent
    ON settings.SessionState(IsCurrent)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_SessionState_IsDeleted
    ON settings.SessionState(IsDeleted);
GO

CREATE INDEX IX_SessionState_UserId
    ON settings.SessionState(UserId);
GO

CREATE INDEX IX_SessionState_StateKey
    ON settings.SessionState(StateKey);
GO

CREATE INDEX IX_SessionState_ExpiresAt
    ON settings.SessionState(ExpiresAt)
    WHERE ExpiresAt IS NOT NULL;
GO

CREATE UNIQUE INDEX UX_SessionState_Id_Current
    ON settings.SessionState(Id)
    WHERE IsCurrent = 1;
GO

CREATE UNIQUE INDEX UX_SessionState_UserId_StateKey_Current
    ON settings.SessionState(UserId, StateKey)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_SessionState_TenantId
    ON settings.SessionState(TenantId);
GO
