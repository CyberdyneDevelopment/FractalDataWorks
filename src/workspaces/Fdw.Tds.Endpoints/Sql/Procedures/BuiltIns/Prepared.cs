using Fdw.Results;
using Fdw.Tds.Endpoints.Hosting;

namespace Fdw.Tds.Endpoints.Sql.Procedures.BuiltIns;

/// <summary>
/// Keeps the statement sp_prepare and sp_prepexec name: @params at position 1, @stmt at position 2.
/// </summary>
internal static class Prepared
{
    /// <summary>Keeps a call's statement on the session.</summary>
    /// <param name="call">The call.</param>
    /// <returns>The handle and the statement kept, or the refusal.</returns>
    [ReturnsResultCodes(20001, 91010)]
    public static Result<(int Handle, PreparedStatement Statement)> Keep(SqlProcedureCall call)
    {
        var declarations = ProcedureArguments.Text(call, "@params", 1, required: false);
        if (!declarations.HasSucceeded(out var declarationsValue))
            return declarations.PassUp<(int, PreparedStatement)>();

        var statement = ProcedureArguments.Text(call, "@stmt", 2, required: true);
        if (!statement.HasSucceeded(out var statementValue))
            return statement.PassUp<(int, PreparedStatement)>();

        var prepared = new PreparedStatement(declarationsValue!, statementValue!);
        return Result<(int, PreparedStatement)>.Succeeded((call.Context.Session.Prepare(prepared), prepared));
    }
}
