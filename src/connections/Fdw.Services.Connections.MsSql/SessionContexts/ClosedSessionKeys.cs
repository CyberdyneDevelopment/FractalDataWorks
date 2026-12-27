namespace Fdw.Services.Connections.MsSql;

/// <summary>
/// The statements that close a <c>SESSION_CONTEXT</c> key a session context does not hold.
/// </summary>
/// <remarks>
/// A read-only key cannot be set again until the connection returns to the pool, but a key that nobody set can be. SQL that a person
/// wrote (a script, or a pipeline step that runs one) could therefore set <c>System</c> to <c>1</c> and pass every row security
/// predicate. Each context that is not the system closes the keys it does not hold: <c>0</c>, or NULL for the tenant, and read-only.
/// The predicates admit <c>1</c> only, so a closed key reads as an absent one.
/// </remarks>
internal static class ClosedSessionKeys
{
    /// <summary>Closes <c>System</c>.</summary>
    internal const string System = " EXEC sp_set_session_context @key = N'System', @value = N'0', @read_only = 1;";

    /// <summary>Closes <c>TenantRun</c>.</summary>
    internal const string TenantRun = " EXEC sp_set_session_context @key = N'TenantRun', @value = N'0', @read_only = 1;";

    /// <summary>Closes <c>TenantId</c> for a caller that acts in no tenant. It still reads as NULL.</summary>
    internal const string TenantId = " EXEC sp_set_session_context @key = N'TenantId', @value = NULL, @read_only = 1;";
}
