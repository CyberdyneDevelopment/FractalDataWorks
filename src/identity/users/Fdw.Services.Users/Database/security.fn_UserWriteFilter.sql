-- Why: the account row is owned by the user's HOME tenant (@HomeTenantId, the TenantId on the
-- account row), not by every tenant the user is a member of. A user who belongs to AFC and NFC
-- is managed -- disabled, made to change their password at next login, renamed -- by AFC's admin
-- if AFC is their home, and never by NFC's. NFC's admin manages the NFC membership and the roles
-- the user holds in NFC, which live in tables of their own (FDW-825).
--
-- WRITE is allowed to: the home tenant (a caller acting in it who may act in it), the global
-- tenant, and the user themselves. A new account is created into the creating caller's tenant,
-- which becomes its home.
CREATE FUNCTION security.fn_UserWriteFilter(
    @UserId        UNIQUEIDENTIFIER
    ,@HomeTenantId UNIQUEIDENTIFIER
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

    -- Acting in the global tenant.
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

    -- Acting in the account's home tenant.
    OR (
        @HomeTenantId = CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER)
        AND @HomeTenantId NOT IN (
            N'FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF',
            N'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE',
            N'DDDDDDDD-DDDD-DDDD-DDDD-DDDDDDDDDDDD')
        AND EXISTS (
            SELECT 1 FROM tenant.UserTenantsConfiguration m
            WHERE m.UserId    = CAST(SESSION_CONTEXT(N'UserId') AS UNIQUEIDENTIFIER)
              AND m.TenantId  IN (@HomeTenantId, N'FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF')
              AND m.IsCurrent = 1
              AND m.IsDeleted = 0
        )
    );
GO
