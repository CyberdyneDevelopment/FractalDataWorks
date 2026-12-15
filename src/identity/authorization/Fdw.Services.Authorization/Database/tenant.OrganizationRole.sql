-- FDW-1593. The OrganizationRole domain: Id, Name, Domain and Implementation. A role an organization defines for its own
-- members: Name is "{OrganizationId}:{RoleName}", so a role name is unique within an organization and the same name can exist in
-- two. Everything else a role is lives on tenant.OrganizationRoleConfiguration, reached through this row.
-- TenantId is the tenant the writing session acts in, as on every configuration table. security.TenantPolicy covers it (FDW-9426):
-- fn_TenantFilter lets a session acting in tenant T read T's rows and the shared rows, and a session acting in the global tenant read
-- every tenant's; fn_TenantWriteFilter guards the writes. The policy does not narrow a read to one organization, so a list still
-- filters on the organization itself.
CREATE TABLE tenant.OrganizationRole
    (
         RowId               INT IDENTITY(1,1) NOT NULL
        ,Id                  UNIQUEIDENTIFIER   NOT NULL
        ,[Name]              VARCHAR(300)      NOT NULL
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
        ,CONSTRAINT PK_OrganizationRole PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_OrganizationRole_Id
    ON tenant.OrganizationRole(Id);
GO

CREATE INDEX IX_OrganizationRole_IsCurrent
    ON tenant.OrganizationRole(IsCurrent);
GO

CREATE INDEX IX_OrganizationRole_IsDeleted
    ON tenant.OrganizationRole(IsDeleted);
GO

-- Why: a role name is unique within an organization. The name carries the organization, so one index says it.
CREATE UNIQUE INDEX UX_OrganizationRole_Name_Current
    ON tenant.OrganizationRole([Name])
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_OrganizationRole_Id_Current
    ON tenant.OrganizationRole(Id)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_OrganizationRole_TenantId
    ON tenant.OrganizationRole(TenantId);
GO

EXEC sys.sp_addextendedproperty
    @name = N'MS_Description', @value = N'The OrganizationRole domain -- names the implementation that holds each role an organization defines.',
    @level0type = N'SCHEMA', @level0name = N'tenant',
    @level1type = N'TABLE',  @level1name = N'OrganizationRole';
GO
