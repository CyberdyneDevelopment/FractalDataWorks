-- Why: the WRITE predicate of settings.ThemeConfiguration (FDW-8232). A tenant's own theme follows
-- security.fn_TenantWriteFilter as before. The default theme is one per server (UX_ThemeConfiguration_IsDefault_Current),
-- so a row with IsDefault = 1 is a shared row by definition: it is admitted only when it is owned by the global or the
-- default tenant, which only the callers fn_TenantWriteFilter lets write a shared row may write (the database owner, the
-- system context, a member of the global tenant acting in it).
--
-- What it refuses that fn_TenantWriteFilter admitted: a default theme owned by a named tenant, which would have been the
-- server's one default yet readable by that tenant alone.
CREATE FUNCTION security.fn_ThemeDefaultWriteFilter(
    @TenantId            UNIQUEIDENTIFIER
    ,@VisibilityGroupId  UNIQUEIDENTIFIER
    ,@IsDefault          BIT
)
RETURNS TABLE
WITH SCHEMABINDING
AS
RETURN SELECT 1 AS fn_result
WHERE
    (@IsDefault = 0 OR @TenantId IN (N'FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF', N'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
    AND EXISTS (SELECT 1 FROM security.fn_TenantWriteFilter(@TenantId, @VisibilityGroupId));
GO
