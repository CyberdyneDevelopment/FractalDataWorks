-- The UserTenants domain: Id, Name, Domain and Implementation. Everything a UserTenants is lives on
-- tenant.UserTenantsConfiguration, reached through this row.
CREATE TABLE tenant.UserTenants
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
        ,CONSTRAINT PK_UserTenants PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_UserTenants_Id
    ON tenant.UserTenants(Id);
GO

CREATE INDEX IX_UserTenants_IsCurrent
    ON tenant.UserTenants(IsCurrent);
GO

CREATE INDEX IX_UserTenants_IsDeleted
    ON tenant.UserTenants(IsDeleted);
GO

CREATE INDEX IX_UserTenants_Name
    ON tenant.UserTenants([Name]);
GO

CREATE UNIQUE INDEX UX_UserTenants_Id_Current
    ON tenant.UserTenants(Id)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_UserTenants_TenantId
    ON tenant.UserTenants(TenantId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The UserTenants domain -- names the implementation that holds each UserTenants.',
    @level0type = N'SCHEMA', @level0name = N'tenant',
    @level1type = N'TABLE',  @level1name = N'UserTenants';
GO
