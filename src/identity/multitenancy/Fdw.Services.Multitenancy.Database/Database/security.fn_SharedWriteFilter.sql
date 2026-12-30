-- Why: the WRITE predicate of tables whose rows mean "for the whole server" (FDW-8232): settings.ServerSetting and
-- settings.ServerSettingConfiguration. Such a row is shared by definition, so it may be written only as a shared row:
-- owned by the global tenant (FFFFFFFF-...) or the default tenant (EEEEEEEE-...), and only by a caller
-- security.fn_TenantWriteFilter lets write a shared row -- the database owner (seeds, sqlpackage), the system context,
-- or a member of the global tenant acting in it.
--
-- What it refuses that fn_TenantWriteFilter admitted: a row owned by a named tenant. A caller acting in tenant T used to
-- insert a server setting whose TenantId came from the session's TenantId column default, so the row was in force in T
-- alone, silently, and its name (unique across tenants) blocked every other tenant's row. A system context working for
-- tenant T (SESSION_CONTEXT TenantId set) would default the row to T in the same way, and is refused too.
--
-- The sentinels are the ones fn_TenantFilter and fn_TenantWriteFilter fix; no other file states them.
CREATE FUNCTION security.fn_SharedWriteFilter(
    @TenantId            UNIQUEIDENTIFIER
    ,@VisibilityGroupId  UNIQUEIDENTIFIER
)
RETURNS TABLE
WITH SCHEMABINDING
AS
RETURN SELECT 1 AS fn_result
WHERE
    @TenantId IN (N'FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF', N'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE')
    AND EXISTS (SELECT 1 FROM security.fn_TenantWriteFilter(@TenantId, @VisibilityGroupId));
GO
