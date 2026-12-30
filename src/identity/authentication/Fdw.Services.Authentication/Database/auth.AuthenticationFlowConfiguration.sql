-- The AuthenticationFlow implementation: what a flow requires of the caller and how long an
-- execution of it lives. Reached only through its domain row.
CREATE TABLE auth.AuthenticationFlowConfiguration
    (
         RowId                       INT IDENTITY(1,1) NOT NULL
        ,AuthenticationFlowRowId     INT                NOT NULL
        ,Audience                VARCHAR(512)      NOT NULL
        ,MinimumAcr              VARCHAR(128)      NULL
        ,ExecutionLifetime       VARCHAR(50)       NOT NULL
        -- Where the key that encrypts this flow's stored state lives: a suspended execution's
        -- context and the token behind a one-time browser code. Names only -- the key itself lives
        -- in the secret manager, and there is no process-wide default key. NULL (both) means the
        -- flow never stores state: it has no federating step and no ReturnUrls, so it never
        -- suspends and never issues a code (password login, tenant switch). A flow that does either
        -- must name both; AuthenticationFlowProvider refuses to load it otherwise.
        ,SecretManagerName       VARCHAR(256)      NULL
        ,SecretKeyName           VARCHAR(256)      NULL
        -- The absolute URLs a browser may be sent back to at the end of this flow, whitespace-
        -- separated, matched exactly. NULL means the flow never returns a browser (password login,
        -- tenant switch): the redirect endpoint refuses such a flow rather than guessing a target.
        ,ReturnUrls              VARCHAR(2000)     NULL
        -- How long the one-time code handed to the browser at the end of this flow stays
        -- redeemable, as an ISO-8601 duration (parsed like ExecutionLifetime). Set exactly when
        -- ReturnUrls is set -- only a flow that returns a browser issues a code -- and NULL
        -- otherwise; AuthenticationFlowProvider refuses a flow where the two disagree (FDW-898).
        ,CodeLifetime            VARCHAR(50)       NULL
        -- The authentication service (a Session-kind service in the host's server-config/auth) this
        -- flow issues a server-side session into, instead of returning a bearer token. NULL means the
        -- flow returns a bearer token. A flow that names one stores state -- the session's claims
        -- are encrypted under this flow's key -- so it must also name SecretManagerName/SecretKeyName;
        -- AuthenticationFlowProvider refuses it otherwise (FDW-903).
        ,SessionServiceName      VARCHAR(256)      NULL
        -- Whether callers may use this flow at all. 0 switches a sign-in method off without deleting
        -- its row: selecting it answers 403, it is not offered, a suspended execution of it cannot
        -- resume, and its sessions and unredeemed codes stop working. No default: every flow row
        -- states it (FDW-910). Who may use an enabled flow is its AuthorizeSignInMethod step's job.
        ,IsEnabled               BIT               NOT NULL
        ,TenantId                    UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId           UNIQUEIDENTIFIER   NULL
        ,IsCurrent                   BIT                NOT NULL DEFAULT 1
        ,IsDeleted                   BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate               DATETIMEOFFSET     NULL
        ,CreateDate                  DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                    VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf            VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate                  DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                    VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf            VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_AuthenticationFlowConfiguration_AuthenticationFlow FOREIGN KEY (AuthenticationFlowRowId) REFERENCES auth.AuthenticationFlow(RowId)
        ,CONSTRAINT PK_AuthenticationFlowConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_AuthenticationFlowConfiguration_IsCurrent
    ON auth.AuthenticationFlowConfiguration(IsCurrent);
GO

CREATE INDEX IX_AuthenticationFlowConfiguration_IsDeleted
    ON auth.AuthenticationFlowConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_AuthenticationFlowConfiguration_AuthenticationFlowRowId_Current
    ON auth.AuthenticationFlowConfiguration(AuthenticationFlowRowId)
    WHERE IsCurrent = 1;
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by AuthenticationFlowRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_AuthenticationFlowConfiguration_AuthenticationFlowRowId
    ON auth.AuthenticationFlowConfiguration(AuthenticationFlowRowId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The AuthenticationFlow implementation -- whether it is switched on (IsEnabled), audience, minimum ACR, execution lifetime, the secret manager and key that encrypt its stored state, the URLs a redirect sign-in may return the browser to, and how long the one-time code it issues stays redeemable.',
    @level0type = N'SCHEMA', @level0name = N'auth',
    @level1type = N'TABLE',  @level1name = N'AuthenticationFlowConfiguration';
GO
