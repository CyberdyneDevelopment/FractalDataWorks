-- The ExternalIdentity implementation: everything a ExternalIdentity carries. Reached only through its domain row --
-- ExternalIdentityRowId is the foreign key to the domain row; the implementation carries no Id of its own.
CREATE TABLE auth.ExternalIdentityConfiguration
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,ExternalIdentityRowId  INT                NOT NULL
        ,Issuer                 VARCHAR(200)      NOT NULL
        -- NULL only for an invitation not yet redeemed: the operator knows the person's address but not
        -- the identifier the issuer will give them. The sign-in that redeems it writes the subject here.
        ,ExternalSubject        VARCHAR(450)      NULL
        -- The address an invitation was written for (FDW-910); NULL for a binding written with its
        -- subject. Read only by a flow whose ResolvePrincipal step opts in to invitations, only while
        -- ExternalSubject is NULL, and only against an address the issuer verified.
        ,InvitedEmail           VARCHAR(320)      NULL
        ,UserId                 UNIQUEIDENTIFIER   NOT NULL
        ,IsActive               BIT                NOT NULL DEFAULT 1
        -- When this binding first resolved a sign-in. NULL means an administrator wrote it and the
        -- issuer has not yet asserted the subject through it: real, but unproven.
        ,BoundAt                DATETIMEOFFSET         NULL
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
        ,CONSTRAINT FK_ExternalIdentityConfiguration_ExternalIdentity FOREIGN KEY (ExternalIdentityRowId) REFERENCES auth.ExternalIdentity(RowId)
        ,CONSTRAINT PK_ExternalIdentityConfiguration PRIMARY KEY CLUSTERED (RowId)
        -- A row names who it is for: the subject (a binding) or the invited address (an invitation).
        ,CONSTRAINT CK_ExternalIdentityConfiguration_SubjectOrInvitation CHECK (ExternalSubject IS NOT NULL OR InvitedEmail IS NOT NULL)
    );
GO

CREATE INDEX IX_ExternalIdentityConfiguration_IsCurrent
    ON auth.ExternalIdentityConfiguration(IsCurrent);
GO

CREATE INDEX IX_ExternalIdentityConfiguration_IsDeleted
    ON auth.ExternalIdentityConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_ExternalIdentityConfiguration_ExternalIdentityRowId_Current
    ON auth.ExternalIdentityConfiguration(ExternalIdentityRowId)
    WHERE IsCurrent = 1;
GO

CREATE UNIQUE INDEX UX_ExternalIdentityConfiguration_Issuer_ExternalSubject_Current
    ON auth.ExternalIdentityConfiguration(Issuer, ExternalSubject)
    WHERE IsCurrent = 1 AND IsDeleted = 0 AND ExternalSubject IS NOT NULL;
GO

-- One open invitation per issuer and address, so an address never names two accounts.
CREATE UNIQUE INDEX UX_ExternalIdentityConfiguration_Issuer_InvitedEmail_Open
    ON auth.ExternalIdentityConfiguration(Issuer, InvitedEmail)
    WHERE IsCurrent = 1 AND IsDeleted = 0 AND ExternalSubject IS NULL;
GO

CREATE INDEX IX_ExternalIdentityConfiguration_UserId
    ON auth.ExternalIdentityConfiguration(UserId)
    WHERE IsActive = 1;
GO

CREATE INDEX IX_ExternalIdentityConfiguration_TenantId
    ON auth.ExternalIdentityConfiguration(TenantId);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by ExternalIdentityRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_ExternalIdentityConfiguration_ExternalIdentityRowId
    ON auth.ExternalIdentityConfiguration(ExternalIdentityRowId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'Binds a subject at an outside authority to a user here. Issuer is the authority''s issuer identifier (the iss a token carries), NOT a sign-in flow''s display name — one row per (Issuer, ExternalSubject) pair, read by ExternalIdentityBinding (a subject already bound resolves the principal directly) and written by JIT provisioners (Fdw.Services.ExternalIdentityProviders.ClaimMapped) the first time an unbound subject is provisioned. An address is never a binding key: it is often unverified, changes, and can be asserted for different people by different providers, so matching on one is the standard account-takeover path in federated login. InvitedEmail is the one narrow exception (FDW-910): an operator-written invitation for one issuer, redeemed once by a sign-in carrying that address verified, through a flow that opted in; redeemed, the row names its subject and is never matched by address again.',
    @level0type = N'SCHEMA', @level0name = N'auth',
    @level1type = N'TABLE',  @level1name = N'ExternalIdentityConfiguration';
GO
