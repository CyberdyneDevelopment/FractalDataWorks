-- =============================================================================
-- authz.UserPermissionGrant
--
-- What each person's role assignments grant: one row per person, assignment, role and permission the role
-- grants, with the assignment's tenant and expiry and the role's own tenant and scope.
--
-- Working this out in the application meant reading every role, permission and role-permission row, one query per
-- row, on every sign-in (21.6 s for the first one after a restart on a dev app with 8,273 users). Here it happens where
-- the rows are, and a caller reads one container filtered to a person.
--
-- What counts is what the composed reads count: a row counts when its domain row and its implementation row are both
-- current and not deleted, and a role's grants count only when the role's own tenant (the implementation row's TenantId) wrote
-- them (a grant owned by any other tenant is not the role's). A role with no grant, or a grant whose permission is gone, is one row with no
-- PermissionName, so the role is still named. The tenant and the expiry are not applied here: the assignment's tenant
-- and expiry are columns, and the caller decides which tenant it acts in and what has expired.
--
-- The base tables carry the tenant row-level security policy, so a caller reads what its tenant context reaches.
-- =============================================================================
CREATE VIEW authz.UserPermissionGrant
WITH SCHEMABINDING
AS
SELECT
     ur.UserId               AS UserId
    ,ur.TenantId             AS AssignmentTenantId
    ,ur.ExpiresAt            AS ExpiresAt
    ,r.Id                    AS RoleId
    ,r.[Name]                AS RoleName
    ,r.IsTenantScoped        AS IsTenantScoped
    ,rc.TenantId             AS RoleTenantId
    ,p.[Name]                AS PermissionName
FROM authz.UserRoleConfiguration ur
INNER JOIN authz.UserRole urd
    ON urd.Id = ur.UserRoleId AND urd.IsCurrent = 1 AND urd.IsDeleted = 0
INNER JOIN authz.Role r
    ON r.Id = ur.RoleId AND r.IsCurrent = 1 AND r.IsDeleted = 0
INNER JOIN authz.RoleConfiguration rc
    ON rc.RoleId = r.Id AND rc.IsCurrent = 1 AND rc.IsDeleted = 0
LEFT JOIN authz.RolePermissionConfiguration rp
    ON rp.RoleId = r.Id AND rp.TenantId = rc.TenantId AND rp.IsCurrent = 1 AND rp.IsDeleted = 0
    AND EXISTS (SELECT 1 FROM authz.RolePermission rpd
                WHERE rpd.Id = rp.RolePermissionId AND rpd.IsCurrent = 1 AND rpd.IsDeleted = 0)
LEFT JOIN authz.Permission p
    ON p.Id = rp.PermissionId AND p.IsCurrent = 1 AND p.IsDeleted = 0
    AND EXISTS (SELECT 1 FROM authz.PermissionConfiguration pc
                WHERE pc.PermissionRowId = p.RowId AND pc.IsCurrent = 1 AND pc.IsDeleted = 0)
WHERE ur.IsCurrent = 1 AND ur.IsDeleted = 0;
GO
