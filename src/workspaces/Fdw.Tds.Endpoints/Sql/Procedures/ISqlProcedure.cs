using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections;
using Fdw.Results;

namespace Fdw.Tds.Endpoints.Sql.Procedures;

/// <summary>
/// A stored procedure this endpoint runs, by RPC or by EXEC.
/// </summary>
public interface ISqlProcedure : ITypeOption<int, ISqlProcedure>
{
    /// <summary>Gets the procedure's name, such as sp_executesql.</summary>
    string SqlName { get; }

    /// <summary>Runs one call.</summary>
    /// <param name="call">The call.</param>
    /// <param name="cancellationToken">A token the client's attention signal cancels.</param>
    /// <returns>The OUTPUT values, or the refusal.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result<SqlProcedureResult>> Execute(SqlProcedureCall call, CancellationToken cancellationToken = default);
}
