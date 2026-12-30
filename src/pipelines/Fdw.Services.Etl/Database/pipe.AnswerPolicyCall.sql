-- FDW-6142: what one call requires under an answer policy. RequirementName is one of Automatic (the call goes on with no request), Refused (the call is refused), NeedsPerson (the person answers) or GrantOrPerson
-- (a stored grant that allows Permission covers it, otherwise the person answers). Permission is the permission a grant must allow to cover the call; it is stated for GrantOrPerson and for nothing else. A child of
-- pipe.AnswerPolicy, written through the configuration save path with the policy.
CREATE TABLE pipe.AnswerPolicyCall
    (
         RowId                      INT IDENTITY(1,1) NOT NULL
        ,Id                         UNIQUEIDENTIFIER   NOT NULL
        -- Why PolicyId has no foreign key: a policy is versioned (its Id repeats across versions), so no key can point at it. A call is read only for a policy that was found.
        ,PolicyId                   UNIQUEIDENTIFIER   NOT NULL
        ,CallName                   VARCHAR(256)       NOT NULL
        ,RequirementName            VARCHAR(50)        NOT NULL
        ,Permission                 NVARCHAR(200)      NULL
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
        ,CONSTRAINT PK_AnswerPolicyCall PRIMARY KEY CLUSTERED (RowId)
        ,CONSTRAINT CK_AnswerPolicyCall_Requirement CHECK (RequirementName IN ('Automatic', 'Refused', 'NeedsPerson', 'GrantOrPerson'))
        ,CONSTRAINT CK_AnswerPolicyCall_Permission CHECK ((RequirementName = 'GrantOrPerson' AND Permission IS NOT NULL) OR (RequirementName <> 'GrantOrPerson' AND Permission IS NULL))
    );
GO

CREATE UNIQUE INDEX UX_AnswerPolicyCall_Id_Current
    ON pipe.AnswerPolicyCall(Id)
    WHERE IsCurrent = 1;
GO

-- One policy states a call once.
CREATE UNIQUE INDEX UX_AnswerPolicyCall_Policy_Call_Current
    ON pipe.AnswerPolicyCall(PolicyId, CallName)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_AnswerPolicyCall_TenantId
    ON pipe.AnswerPolicyCall(TenantId);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by Id with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_AnswerPolicyCall_Id
    ON pipe.AnswerPolicyCall(Id);
GO

EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'FDW-6142: what one call requires under an answer policy (pipe.AnswerPolicy): Automatic, Refused, NeedsPerson or GrantOrPerson (with the permission a stored grant must allow).',
    @level0type = N'SCHEMA', @level0name = N'pipe', @level1type = N'TABLE', @level1name = N'AnswerPolicyCall';
GO
