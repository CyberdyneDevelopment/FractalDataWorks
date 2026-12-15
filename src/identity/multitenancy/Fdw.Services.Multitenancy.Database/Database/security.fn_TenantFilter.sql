-- Why: the READ predicate for every tenant-scoped table. What a caller may WRITE is a separate
-- question with a stricter answer -- security.fn_TenantWriteFilter -- because shared rows are
-- readable by every tenant and writable only from the global tenant.
--
-- The tenancy model this enforces (FDW-825):
--   * Acting in the GLOBAL tenant (FFFFFFFF-...) you see every tenant's data.
--   * Acting in any other tenant T you see T's data and nothing of any other tenant.
--   * Data owned by the global tenant, and data owned by the default tenant (EEEEEEEE-...,
--     "no specific tenant", what every TenantId column falls back to when nothing is acting
--     in a tenant), is readable by every tenant.
--   * Data owned by the system tenant (DDDDDDDD-...) is readable only from system context.
--
-- SESSION_CONTEXT keys, all set read-only by the connection layer before any statement runs:
--   System          '1' only for an explicit system elevation. System is a positive assertion,
--                   never the absence of an identity: a connection that sets no keys at all
--                   sees NOTHING. (Before FDW-825 a missing UserId meant "system, see
--                   everything", so any connection that skipped the connection layer -- a tool,
--                   a job store, a future connection type -- read every tenant's rows.)
--   UserId          the calling principal.
--   TenantId        the tenant the caller is ACTING in -- the token's tenant. A system elevation
--                   may also carry one (a background run working for a tenant); it only steers
--                   which tenant new rows default to, never visibility.
--   TenantRun       '1' for a tenant run: work a tenant set running (a pipeline), acting as no
--                   person. UserId then names the run's principal (the pipeline) and TenantId the
--                   tenant it runs in. A tenant run is not a member of anything; the tenant-run
--                   branch below admits it to its own tenant's rows (FDW-1087), and a tenant run
--                   of the global tenant to every tenant's rows, read only (FDW-3170).
--
-- Acting in a tenant requires MEMBERSHIP -- a current tenant.UserTenantsConfiguration row for
-- (UserId, TenantId) -- or membership in the global tenant, which is what lets a global user
-- operate as any tenant. Membership is the same table the tenant-switch gate and login read,
-- so there is exactly one answer to "may this user act in this tenant".
--
-- Why the database owner is exempt: sa and every sysadmin map to dbo, which is what the seed
-- scripts, sqlpackage and the operator's query tools connect as. Application logins are named
-- database users (CYBERDYNE\reference-*-svc) -- db_owner members, but never dbo -- so the
-- exemption cannot be reached from an application connection.
--
-- Visibility groups: a row carrying a VisibilityGroupId is narrowed further. GroupType 'Org'
-- admits members of that org through tenant.TenantOrgAccess; GroupType 'Restricted' admits no
-- caller at all: a Restricted row is readable from system context only. No key or permission
-- lets a user read one -- a secret is used by the platform, never read by a person (FDW-1086).
CREATE FUNCTION security.fn_TenantFilter(
    @TenantId            UNIQUEIDENTIFIER
    ,@VisibilityGroupId  UNIQUEIDENTIFIER
)
RETURNS TABLE
WITH SCHEMABINDING
AS
RETURN SELECT 1 AS fn_result
WHERE
    -- System: the database owner, or an explicit elevation. Sees everything, the system tenant
    -- included.
    USER_NAME() = N'dbo'
    OR CAST(SESSION_CONTEXT(N'System') AS VARCHAR(1)) = N'1'

    -- Shared rows: owned by the global or the default tenant, no visibility group. Readable by
    -- every identified caller, in every tenant.
    OR (
        SESSION_CONTEXT(N'UserId') IS NOT NULL
        AND @VisibilityGroupId IS NULL
        AND @TenantId IN (N'FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF', N'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE')
    )

    -- Acting in the global tenant: every tenant's rows except two, which only the system
    -- context reads -- system-tenant rows and Restricted rows.
    OR (
        CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER) = N'FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF'
        AND @TenantId <> N'DDDDDDDD-DDDD-DDDD-DDDD-DDDDDDDDDDDD'
        AND EXISTS (
            SELECT 1 FROM tenant.UserTenantsConfiguration m
            WHERE m.UserId    = CAST(SESSION_CONTEXT(N'UserId') AS UNIQUEIDENTIFIER)
              AND m.TenantId  = N'FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF'
              AND m.IsCurrent = 1
              AND m.IsDeleted = 0
        )
        AND NOT EXISTS (
            SELECT 1 FROM security.VisibilityGroup vg
            WHERE vg.GroupId    = @VisibilityGroupId
              AND vg.GroupType  = N'Restricted'
              AND vg.IsCurrent  = 1
              AND vg.IsDeleted  = 0
        )
    )

    -- Acting in tenant T, row owned by T with no visibility group: members of T, and global
    -- members operating as T. Never the system tenant: its rows are readable only from system
    -- context, whoever switches into it. (Default-tenant rows are shared -- readable above.)
    OR (
        @VisibilityGroupId IS NULL
        AND @TenantId <> N'DDDDDDDD-DDDD-DDDD-DDDD-DDDDDDDDDDDD'
        AND @TenantId = CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER)
        AND EXISTS (
            SELECT 1 FROM tenant.UserTenantsConfiguration m
            WHERE m.UserId    = CAST(SESSION_CONTEXT(N'UserId') AS UNIQUEIDENTIFIER)
              AND m.TenantId  IN (@TenantId, N'FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF')
              AND m.IsCurrent = 1
              AND m.IsDeleted = 0
        )
    )

    -- A tenant run acting in T: T's own rows with no visibility group. Never the system tenant's,
    -- never a Restricted or Org-narrowed row; it reads shared rows through the shared branch above. No membership join: a tenant run is
    -- authorised by the tenant that recorded it, not by a person (FDW-1087).
    OR (
        CAST(SESSION_CONTEXT(N'TenantRun') AS VARCHAR(1)) = N'1'
        AND SESSION_CONTEXT(N'UserId') IS NOT NULL
        AND @VisibilityGroupId IS NULL
        AND @TenantId = CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER)
        AND @TenantId NOT IN (
            N'FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF',
            N'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE',
            N'DDDDDDDD-DDDD-DDDD-DDDD-DDDDDDDDDDDD')
    )

    -- A tenant run acting in the global tenant: every tenant's rows except two, the same rows a person acting in the global tenant reads --
    -- system-tenant rows and Restricted rows stay with the system context. No membership join: a tenant run is authorised by the tenant that
    -- recorded it, not by a person (FDW-1087). It reads across tenants and writes nowhere outside its own tenant: fn_TenantWriteFilter is
    -- unchanged (FDW-3170).
    OR (
        CAST(SESSION_CONTEXT(N'TenantRun') AS VARCHAR(1)) = N'1'
        AND SESSION_CONTEXT(N'UserId') IS NOT NULL
        AND CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER) = N'FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF'
        AND @TenantId <> N'DDDDDDDD-DDDD-DDDD-DDDD-DDDDDDDDDDDD'
        AND NOT EXISTS (
            SELECT 1 FROM security.VisibilityGroup vg
            WHERE vg.GroupId    = @VisibilityGroupId
              AND vg.GroupType  = N'Restricted'
              AND vg.IsCurrent  = 1
              AND vg.IsDeleted  = 0
        )
    )

    -- Acting in tenant T, row owned by T and narrowed to an org: members of that org in T.
    OR (
        @TenantId <> N'DDDDDDDD-DDDD-DDDD-DDDD-DDDDDDDDDDDD'
        AND @TenantId = CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER)
        AND EXISTS (
            SELECT 1 FROM security.VisibilityGroup vg
            JOIN tenant.TenantOrgAccess a
                ON a.OrgId     = vg.OrgId
               AND a.TenantId  = @TenantId
               AND a.IsCurrent = 1
               AND a.IsDeleted = 0
            WHERE vg.GroupId   = @VisibilityGroupId
              AND vg.GroupType = N'Org'
              AND vg.IsCurrent = 1
              AND vg.IsDeleted = 0
              AND a.UserId     = CAST(SESSION_CONTEXT(N'UserId') AS UNIQUEIDENTIFIER)
        )
    );
GO
