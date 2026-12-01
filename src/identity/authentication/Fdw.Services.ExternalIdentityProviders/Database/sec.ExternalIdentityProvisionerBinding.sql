-- The ExternalIdentityProvisionerBinding domain: Id, Name, Domain and Implementation. Everything a ExternalIdentityProvisionerBinding is lives on
-- sec.ExternalIdentityProvisionerBindingConfiguration, reached through this row.
CREATE TABLE sec.ExternalIdentityProvisionerBinding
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
        ,CONSTRAINT PK_ExternalIdentityProvisionerBinding PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_ExternalIdentityProvisionerBinding_Id
    ON sec.ExternalIdentityProvisionerBinding(Id);
GO

CREATE INDEX IX_ExternalIdentityProvisionerBinding_IsCurrent
    ON sec.ExternalIdentityProvisionerBinding(IsCurrent);
GO

CREATE INDEX IX_ExternalIdentityProvisionerBinding_IsDeleted
    ON sec.ExternalIdentityProvisionerBinding(IsDeleted);
GO

CREATE INDEX IX_ExternalIdentityProvisionerBinding_Name
    ON sec.ExternalIdentityProvisionerBinding([Name]);
GO

CREATE UNIQUE INDEX UX_ExternalIdentityProvisionerBinding_Id_Current
    ON sec.ExternalIdentityProvisionerBinding(Id)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_ExternalIdentityProvisionerBinding_TenantId
    ON sec.ExternalIdentityProvisionerBinding(TenantId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The ExternalIdentityProvisionerBinding domain -- names the implementation that holds each ExternalIdentityProvisionerBinding.',
    @level0type = N'SCHEMA', @level0name = N'sec',
    @level1type = N'TABLE',  @level1name = N'ExternalIdentityProvisionerBinding';
GO
