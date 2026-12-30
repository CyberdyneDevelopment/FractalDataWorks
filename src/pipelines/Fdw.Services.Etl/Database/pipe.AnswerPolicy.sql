-- FDW-6142 (story 10, a run asks its person): an answer policy says how long an answer request lasts (ExpiresAfterSeconds, stated by the policy and never assumed: a policy without it is refused) and,
-- in pipe.AnswerPolicyCall, which calls need the person, which a stored grant (pipe.RunGrant) covers, which run on their own and which are refused. A definition an operator controls, so it is ConfigurationDb (pipe),
-- versioned and under the tenant's row-level security. The Ask component of a pipeline states a policy; the request keeps the ExpiresAt the policy's seconds gave it when it was asked.
CREATE TABLE pipe.AnswerPolicy
    (
         RowId                      INT IDENTITY(1,1) NOT NULL
        ,Id                         UNIQUEIDENTIFIER   NOT NULL
        ,Name                       VARCHAR(256)       NOT NULL
        -- How long an answer request of this policy stays open once it is asked. Positive; stated by the policy, no value is assumed.
        ,ExpiresAfterSeconds        INT                NOT NULL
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
        ,CONSTRAINT PK_AnswerPolicy PRIMARY KEY CLUSTERED (RowId)
        ,CONSTRAINT CK_AnswerPolicy_ExpiresAfterSeconds CHECK (ExpiresAfterSeconds > 0)
    );
GO

CREATE UNIQUE INDEX UX_AnswerPolicy_Id_Current
    ON pipe.AnswerPolicy(Id)
    WHERE IsCurrent = 1;
GO

CREATE UNIQUE INDEX UX_AnswerPolicy_Name_Current
    ON pipe.AnswerPolicy(TenantId, Name)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

-- One shared row of a name (FDW-10935): a tenant without its own row reads the shared one, and nothing orders two. The global and default tenant.
CREATE UNIQUE INDEX UX_AnswerPolicy_Name_Shared_Current
    ON pipe.AnswerPolicy([Name])
    WHERE TenantId IN ('FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF', 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE') AND IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_AnswerPolicy_TenantId
    ON pipe.AnswerPolicy(TenantId);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by Id with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_AnswerPolicy_Id
    ON pipe.AnswerPolicy(Id);
GO

EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'FDW-6142: a policy for the answer requests of runs: how long a request lasts (ExpiresAfterSeconds) and, in pipe.AnswerPolicyCall, what each call requires. An Ask component of a pipeline states one.',
    @level0type = N'SCHEMA', @level0name = N'pipe', @level1type = N'TABLE', @level1name = N'AnswerPolicy';
GO
