-- Why: usr.UsersConfiguration carries no user id of its own -- it hangs from its account row,
-- usr.Users, by UsersRowId (FDW-892). A security predicate can only be handed the table's own
-- columns, so this reaches the account through that foreign key and applies the account's filter,
-- security.fn_UserFilter, unchanged. See that file for who may read which accounts.
CREATE FUNCTION security.fn_UserConfigurationFilter(
    @UsersRowId INT
    ,@TenantId  UNIQUEIDENTIFIER
)
RETURNS TABLE
WITH SCHEMABINDING
AS
RETURN SELECT f.fn_result
FROM usr.Users u
CROSS APPLY security.fn_UserFilter(u.Id, @TenantId) f
WHERE u.RowId = @UsersRowId;
GO
