-- Why: Materialized access table — collapses User → Tenant → Org → Role → Permission
-- into flat rows for RLS predicate and app-layer permission checks.
-- Populated at login, refreshed on role/org changes. Extensible with new columns.
CREATE TABLE tenant.TenantOrgAccess
    (
         RowId                INT IDENTITY(1,1) NOT NULL
        ,UserId               UNIQUEIDENTIFIER   NOT NULL
        ,TenantId             UNIQUEIDENTIFIER   NOT NULL
        ,VisibilityGroupId    UNIQUEIDENTIFIER   NULL
        ,OrgId                UNIQUEIDENTIFIER   NULL
        ,RoleName             VARCHAR(50)       NOT NULL
        ,PermissionName       VARCHAR(200)      NOT NULL
        ,IsCurrent            BIT                NOT NULL DEFAULT 1
        ,IsDeleted            BIT                NOT NULL DEFAULT 0
        ,CreateDate           DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CONSTRAINT PK_TenantOrgAccess PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_TenantOrgAccess_UserId_TenantId
    ON tenant.TenantOrgAccess(UserId, TenantId);
GO

CREATE INDEX IX_TenantOrgAccess_OrgId
    ON tenant.TenantOrgAccess(OrgId);
GO

-- FDW-1593. A person holds a permission in an organization once among the live rows. (One ROLE per person per organization is the
-- write path's rule: a role is many permissions, and the role is a column of every row.)
CREATE UNIQUE INDEX UX_TenantOrgAccess_User_Org_Permission_Current
    ON tenant.TenantOrgAccess(UserId, TenantId, OrgId, PermissionName)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO
