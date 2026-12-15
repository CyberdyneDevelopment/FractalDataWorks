-- The ExternalIdentity domain: Id, Name, Domain and Implementation. Everything a ExternalIdentity is lives on
-- auth.ExternalIdentityConfiguration, reached through this row.
CREATE TABLE auth.ExternalIdentity
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,[Name]              VARCHAR(256)      NOT NULL
        ,Domain              VARCHAR(100)      NOT NULL
        ,Implementation      VARCHAR(100)      NOT NULL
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
        ,CONSTRAINT PK_ExternalIdentity PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_ExternalIdentity_Id
    ON auth.ExternalIdentity(Id);
GO

CREATE INDEX IX_ExternalIdentity_IsCurrent
    ON auth.ExternalIdentity(IsCurrent);
GO

CREATE INDEX IX_ExternalIdentity_IsDeleted
    ON auth.ExternalIdentity(IsDeleted);
GO

CREATE INDEX IX_ExternalIdentity_Name
    ON auth.ExternalIdentity([Name]);
GO

CREATE UNIQUE INDEX UX_ExternalIdentity_Id_Current
    ON auth.ExternalIdentity(Id)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_ExternalIdentity_TenantId
    ON auth.ExternalIdentity(TenantId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The ExternalIdentity domain -- names the implementation that holds each ExternalIdentity.',
    @level0type = N'SCHEMA', @level0name = N'auth',
    @level1type = N'TABLE',  @level1name = N'ExternalIdentity';
GO
