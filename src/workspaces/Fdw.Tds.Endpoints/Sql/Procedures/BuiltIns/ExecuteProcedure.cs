using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Tds.Endpoints.Sql.Procedures.BuiltIns;

/// <summary>
/// sp_execute @handle [, value ...]: runs a statement sp_prepare kept. A handle never prepared, or since
/// unprepared, is error 8179.
/// </summary>
[TypeOption(typeof(SqlProcedures), "Execute", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class ExecuteProcedure : SqlProcedureBase
{
    /// <summary>Initializes a new instance of the <see cref="ExecuteProcedure"/> class.</summary>
    public ExecuteProcedure()
        : base(name: "Execute", sqlName: "sp_execute")
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result<SqlProcedureResult>> Execute(SqlProcedureCall call, CancellationToken cancellationToken = default)
    {
        var handle = ProcedureArguments.Handle(call, "@handle", 0);
        if (!handle.HasSucceeded(out var handleValue))
            return handle.PassUp<SqlProcedureResult>();

        if (!call.Context.Session.TryGetPrepared(handleValue, out var prepared))
            return SqlRefusal.Refuse<SqlProcedureResult>(SqlServerErrors.UnknownPreparedHandle(handleValue), call.Context.Logger);

        return await ParameterizedBatch.Run(call, prepared.ParameterDeclarations, prepared.Text, firstValue: 1, cancellationToken).ConfigureAwait(false);
    }
}
