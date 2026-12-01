-- Why: user accounts are not owned by one tenant the way a dataset is. A user belongs to every
-- tenant they hold a membership in (tenant.UserTenantsConfiguration), and has exactly one HOME
-- tenant -- the TenantId on their account row -- which owns the account itself (FDW-825).
--
-- READ: a caller acting in tenant T sees the users who are members of T and the users whose home
-- is T. A caller acting in the global tenant sees every user. Every caller sees their own account.
-- So a tenant admin can list and manage the people in their tenant and learns nothing about anyone
-- else's.
--
-- Why home as well as membership: home is what a tenant may WRITE (fn_UserWriteFilter), and a
-- tenant must be able to read back what it wrote. Creating a user writes the account in the
-- creator's tenant before the membership that would make it visible exists -- the provider's
-- read-back of the new account found nothing and the save failed.
--
-- The default (EEEEEEEE-...) and system (DDDDDDDD-...) tenants are never a place anyone acts:
-- acting in either admits nothing through the per-tenant branches. Every user holds a
-- default-tenant membership, so without this a caller switched into the default tenant would
-- list every account.
--
-- @UserId is the account's user id (usr.Users.Id); @TenantId is
-- the account's home tenant. Keys and the database-owner exemption are the same as
-- fn_TenantFilter -- see that file.
CREATE FUNCTION security.fn_UserFilter(
    @UserId    UNIQUEIDENTIFIER
    ,@TenantId UNIQUEIDENTIFIER
)
RETURNS TABLE
WITH SCHEMABINDING
AS
RETURN SELECT 1 AS fn_result
WHERE
    USER_NAME() = N'dbo'
    OR CAST(SESSION_CONTEXT(N'System') AS VARCHAR(1)) = N'1'

    -- Your own account.
    OR @UserId = CAST(SESSION_CONTEXT(N'UserId') AS UNIQUEIDENTIFIER)

    -- Acting in the global tenant: every account.
    OR (
        CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER) = N'FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF'
        AND EXISTS (
            SELECT 1 FROM tenant.UserTenantsConfiguration m
            WHERE m.UserId    = CAST(SESSION_CONTEXT(N'UserId') AS UNIQUEIDENTIFIER)
              AND m.TenantId  = N'FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF'
              AND m.IsCurrent = 1
              AND m.IsDeleted = 0
        )
    )

    -- Acting in tenant T: the accounts that are members of T or whose home is T, for a caller who
    -- may act in T. Never for the default or system tenant.
    OR (
        CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER) NOT IN
            (N'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE', N'DDDDDDDD-DDDD-DDDD-DDDD-DDDDDDDDDDDD')
        AND (
            @TenantId = CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER)
            OR EXISTS (
                SELECT 1 FROM tenant.UserTenantsConfiguration target
                WHERE target.UserId    = @UserId
                  AND target.TenantId  = CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER)
                  AND target.IsCurrent = 1
                  AND target.IsDeleted = 0
            )
        )
        AND EXISTS (
            SELECT 1 FROM tenant.UserTenantsConfiguration m
            WHERE m.UserId    = CAST(SESSION_CONTEXT(N'UserId') AS UNIQUEIDENTIFIER)
              AND m.TenantId  IN (CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), N'FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF')
              AND m.IsCurrent = 1
              AND m.IsDeleted = 0
        )
    );
GO
