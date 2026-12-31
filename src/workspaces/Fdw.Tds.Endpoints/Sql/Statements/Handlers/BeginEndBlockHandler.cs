using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace Fdw.Tds.Endpoints.Sql.Statements.Handlers;

/// <summary>
/// BEGIN ... END: runs the block's statements in order, each ending in its own DONE.
/// </summary>
[TypeOption(typeof(SqlStatementHandlers), "BeginEndBlock", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class BeginEndBlockHandler : SqlStatementHandlerBase<BeginEndBlockStatement>
{
    /// <summary>Initializes a new instance of the <see cref="BeginEndBlockHandler"/> class.</summary>
    public BeginEndBlockHandler()
        : base("BeginEndBlock")
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<SqlStatementOutcome>> Run(BeginEndBlockStatement statement, SqlExecutionContext context, CancellationToken cancellationToken)
    {
        var ran = await SqlBatchRunner.Run(statement.StatementList.Statements, context, cancellationToken).ConfigureAwait(false);
        return !ran.IsSuccess
            ? ran.PassUp<SqlStatementOutcome>()
            : Result<SqlStatementOutcome>.Succeeded(SqlStatementOutcome.Block());
    }
}
