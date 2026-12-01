-- Why: the WRITE predicate for every tenant-scoped table, separate from fn_TenantFilter because
-- the answers differ. Every tenant may READ shared rows (global- and default-tenant owned); only
-- the global tenant may WRITE them. Using the read predicate as the block predicate -- as every
-- policy did before FDW-825 -- let any tenant insert rows tagged global, and update or delete
-- the shared rows every other tenant reads.
--
-- Applied four times per table: AFTER INSERT and AFTER UPDATE judge the row as written (a
-- caller cannot create, or move a row into, a tenant it may not write), BEFORE UPDATE and
-- BEFORE DELETE judge the row as it stands (a caller cannot modify or remove a row it may not
-- write, even one it can read).
--
-- Keys and exemptions are the same as fn_TenantFilter -- see that file.
CREATE FUNCTION security.fn_TenantWriteFilter(
    @TenantId            UNIQUEIDENTIFIER
    ,@VisibilityGroupId  UNIQUEIDENTIFIER
)
RETURNS TABLE
WITH SCHEMABINDING
AS
RETURN SELECT 1 AS fn_result
WHERE
    -- System: the database owner, or an explicit elevation.
    USER_NAME() = N'dbo'
    OR CAST(SESSION_CONTEXT(N'System') AS VARCHAR(1)) = N'1'

    -- Acting in the global tenant: any tenant's rows, shared rows included. Never the system
    -- tenant's, and never a Restricted row: those are the system context's alone (FDW-1086).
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

    -- Acting in tenant T: only T's own rows. The sentinels are excluded explicitly so that a
    -- session acting "in" one of them -- none is selectable, but the database does not rely on
    -- that -- still cannot write shared or system rows.
    OR (
        @VisibilityGroupId IS NULL
        AND @TenantId = CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER)
        AND @TenantId NOT IN (
            N'FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF',
            N'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE',
            N'DDDDDDDD-DDDD-DDDD-DDDD-DDDDDDDDDDDD')
        AND EXISTS (
            SELECT 1 FROM tenant.UserTenantsConfiguration m
            WHERE m.UserId    = CAST(SESSION_CONTEXT(N'UserId') AS UNIQUEIDENTIFIER)
              AND m.TenantId  IN (@TenantId, N'FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF')
              AND m.IsCurrent = 1
              AND m.IsDeleted = 0
        )
    )

    -- A tenant run acting in T: T's own rows with no visibility group. Never the system tenant's,
    -- never a Restricted or Org-narrowed row; and never a shared row, which only the global tenant writes. No membership join: a tenant run is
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

    -- Acting in tenant T, row narrowed to an org in T: members of that org.
    OR (
        @TenantId = CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER)
        AND @TenantId NOT IN (
            N'FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF',
            N'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE',
            N'DDDDDDDD-DDDD-DDDD-DDDD-DDDDDDDDDDDD')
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
