-- Why: usr.UsersConfiguration carries no user id of its own -- it hangs from its account row,
-- usr.Users, by UsersRowId (FDW-892). A security predicate can only be handed the table's own
-- columns, so this reaches the account through that foreign key and applies the account's write
-- filter, security.fn_UserWriteFilter, unchanged. See that file for who may write which accounts.
CREATE FUNCTION security.fn_UserConfigurationWriteFilter(
    @UsersRowId    INT
    ,@HomeTenantId UNIQUEIDENTIFIER
)
RETURNS TABLE
WITH SCHEMABINDING
AS
RETURN SELECT f.fn_result
FROM usr.Users u
CROSS APPLY security.fn_UserWriteFilter(u.Id, @HomeTenantId) f
WHERE u.RowId = @UsersRowId;
GO
