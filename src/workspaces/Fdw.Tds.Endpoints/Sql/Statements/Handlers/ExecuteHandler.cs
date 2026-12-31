using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Tds.Endpoints.Sql.Expressions;
using Fdw.Tds.Endpoints.Sql.Procedures;
using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace Fdw.Tds.Endpoints.Sql.Statements.Handlers;

/// <summary>
/// EXEC: a procedure this server runs (sp_executesql and the prepared-statement procedures), or EXEC('text'),
/// which runs the text as a batch of its own.
/// </summary>
/// <remarks>
/// A procedure's OUTPUT parameters are assigned back to the variables the call names. Any procedure this
/// server does not run is error 2812, as SQL Server reports one it cannot find.
/// </remarks>
[TypeOption(typeof(SqlStatementHandlers), "Execute", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class ExecuteHandler : SqlStatementHandlerBase<ExecuteStatement>
{
    /// <summary>Initializes a new instance of the <see cref="ExecuteHandler"/> class.</summary>
    public ExecuteHandler()
        : base("Execute")
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<SqlStatementOutcome>> Run(ExecuteStatement statement, SqlExecutionContext context, CancellationToken cancellationToken)
    {
        var entity = statement.ExecuteSpecification.ExecutableEntity;
        var handler = entity is { } named ? ExecutableEntityHandlers.ByName(named.GetType().Name) : ExecutableEntityHandlers.NotFound;
        var ran = ReferenceEquals(handler, ExecutableEntityHandlers.NotFound)
            ? SqlRefusal.Refuse(SqlServerErrors.NotSupported(SqlText.Of(statement), statement.StartLine), context.Logger)
            : await handler.Run(entity, context, cancellationToken).ConfigureAwait(false);

        return !ran.IsSuccess
            ? ran.PassUp<SqlStatementOutcome>()
            : Result<SqlStatementOutcome>.Succeeded(SqlStatementOutcome.Block());
    }

    // EXEC('...'): the text runs as a batch with variables of its own, as SQL Server runs it.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result> Text(ExecutableStringList list, SqlExecutionContext context, CancellationToken cancellationToken)
    {
        var text = new StringBuilder();
        foreach (var part in list.Strings)
        {
            var value = SqlExpressions.Evaluate(part, SqlScope.Of(context));
            if (!value.HasSucceeded(out var valueValue))
                return value.PassUp();

            text.Append(valueValue is null ? string.Empty : SqlValues.ToText(valueValue));
        }

        var nested = context.Nested(new SqlVariables(), context.InProcedure, list.StartLine);
        if (!nested.HasSucceeded(out var nestedValue))
            return nested.PassUp();

        return await SqlBatchRunner.Run(text.ToString(), nestedValue!, cancellationToken).ConfigureAwait(false);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result> Procedure(ExecutableProcedureReference reference, SqlExecutionContext context, CancellationToken cancellationToken)
    {
        if (reference.ProcedureReference?.ProcedureReference is not { } named)
            return SqlRefusal.Refuse(SqlServerErrors.NotSupported("EXEC of a procedure named by a variable", reference.StartLine), context.Logger);

        var name = named.Name;
        if (!SqlProcedures.TryFind(name.BaseIdentifier.Value, out var procedure))
            return SqlRefusal.Refuse(SqlServerErrors.ProcedureNotFound(SqlText.Of(name), reference.StartLine), context.Logger);

        var arguments = Arguments(reference.Parameters, context);
        if (!arguments.HasSucceeded(out var argumentsValue))
            return arguments.PassUp();

        var result = await procedure.Execute(new SqlProcedureCall(context, procedure.SqlName, argumentsValue!, reference.StartLine), cancellationToken).ConfigureAwait(false);
        if (!result.HasSucceeded(out var resultValue))
            return result.PassUp();

        return AssignOutputs(reference.Parameters, resultValue!, context);
    }

    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    private static Result<IReadOnlyList<SqlProcedureArgument>> Arguments(IList<ExecuteParameter> parameters, SqlExecutionContext context)
    {
        var arguments = new List<SqlProcedureArgument>(parameters.Count);
        for (var i = 0; i < parameters.Count; i++)
        {
            var value = SqlExpressions.Evaluate(parameters[i].ParameterValue, SqlScope.Of(context));
            if (!value.HasSucceeded(out var valueValue))
                return value.PassUp<IReadOnlyList<SqlProcedureArgument>>();

            var name = parameters[i].Variable?.Name is { } named ? named : string.Empty;
            arguments.Add(new SqlProcedureArgument(i, name, valueValue, parameters[i].IsOutput));
        }

        return Result<IReadOnlyList<SqlProcedureArgument>>.Succeeded(arguments);
    }

    // EXEC p @x = @y OUTPUT: the procedure's output for that argument is assigned to @y.
    [ReturnsResultCodes(20001)]
    private static Result AssignOutputs(IList<ExecuteParameter> parameters, SqlProcedureResult result, SqlExecutionContext context)
    {
        foreach (var output in result.Outputs)
        {
            if (parameters[output.Ordinal].ParameterValue is VariableReference target && !context.Variables.TrySet(target.Name, output.Value))
                return SqlRefusal.Refuse(SqlServerErrors.MustDeclareVariable(target.Name, target.StartLine), context.Logger);
        }

        return Result.Succeeded();
    }
}
