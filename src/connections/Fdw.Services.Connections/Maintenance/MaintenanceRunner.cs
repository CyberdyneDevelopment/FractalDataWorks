using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Logging;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Connections.Maintenance;

/// <summary>
/// Runs a maintenance command the same way for every SQL connection (FDW-10372): the database plans the work, then each statement
/// of the plan runs by itself.
/// </summary>
public static class MaintenanceRunner
{
    /// <summary>Runs a maintenance command.</summary>
    /// <remarks>
    /// A problem in the plan stops the command before anything runs. A statement that fails does not stop the ones after it, so one
    /// index that cannot be rebuilt does not keep the rest from it; the command then answers a failure.
    /// </remarks>
    /// <param name="command">The maintenance command.</param>
    /// <param name="translators">The translators of the connection's database.</param>
    /// <param name="connectionName">The connection's name, for messages.</param>
    /// <param name="read">Runs a query on the connection and answers its rows.</param>
    /// <param name="run">Runs a statement on the connection and answers the rows it affected.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What was done, or why the command was refused or failed.</returns>
    public static async Task<IGenericResult<MaintenanceOutcome>> Run(
        IMaintenanceCommand command,
        IEnumerable<IMaintenanceTranslator> translators,
        string connectionName,
        Func<MaintenanceStatement, CancellationToken, Task<IGenericResult<IReadOnlyList<IDictionary<string, object?>>>>> read,
        Func<MaintenanceStatement, CancellationToken, Task<IGenericResult<int>>> run,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        var problem = command.FirstProblem();
        if (problem is not null)
        {
            return GenericResult<MaintenanceOutcome>.Failure(MaintenanceLog.Refused(logger, command.CommandType, connectionName, problem.Message));
        }

        var plan = translators.FirstOrDefault(translator => string.Equals(translator.Name, command.CommandType, StringComparison.Ordinal))?.Plan(command);
        if (plan is null)
        {
            return GenericResult<MaintenanceOutcome>.Failure(MaintenanceLog.NotSupported(logger, command.CommandType, connectionName));
        }

        var planned = await read(plan.Query, cancellationToken).ConfigureAwait(false);
        if (planned.IsFailure || planned.Value is not { } rows)
        {
            return planned.ToNewResult<MaintenanceOutcome>();
        }

        if (rows.Any(row => Text(row, MaintenancePlan.TargetColumn).Length == 0 || Text(row, MaintenancePlan.ActionColumn).Length == 0))
        {
            return GenericResult<MaintenanceOutcome>.Failure(MaintenanceLog.PlanUnreadable(logger, command.CommandType, connectionName));
        }

        var refusals = rows
            .Where(row => Text(row, MaintenancePlan.ProblemColumn).Length > 0)
            .Select(row => MaintenanceLog.CannotBeDone(
                logger, command.CommandType, connectionName, Text(row, MaintenancePlan.TargetColumn), Text(row, MaintenancePlan.ProblemColumn)))
            .ToList();
        return refusals.Count > 0
            ? GenericResult<MaintenanceOutcome>.Failure(refusals)
            : await RunEach(command.CommandType, rows, plan.Parameters, connectionName, run, logger, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<IGenericResult<MaintenanceOutcome>> RunEach(
        string commandType,
        IReadOnlyList<IDictionary<string, object?>> rows,
        IReadOnlyList<ScriptParameter> parameters,
        string connectionName,
        Func<MaintenanceStatement, CancellationToken, Task<IGenericResult<int>>> run,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        var done = new List<MaintenanceAction>();
        var failedTargets = new List<string>();
        IGenericResult? firstFailure = null;
        long affected = 0;

        foreach (var row in rows)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return GenericResult<MaintenanceOutcome>.Failure(MaintenanceLog.Cancelled(logger, commandType, connectionName, done.Count, rows.Count));
            }

            var action = new MaintenanceAction(Text(row, MaintenancePlan.TargetColumn), Text(row, MaintenancePlan.ActionColumn));
            var statement = Text(row, MaintenancePlan.StatementColumn);
            if (statement.Length > 0)
            {
                MaintenanceLog.Running(logger, commandType, connectionName, action.Action, action.Target);
                var ran = await run(new MaintenanceStatement(statement, parameters), cancellationToken).ConfigureAwait(false);
                if (ran.IsFailure)
                {
                    firstFailure ??= ran;
                    failedTargets.Add(action.Target);
                    continue;
                }

                // A statement that changes no rows answers -1.
                affected += Math.Max(ran.Value, 0);
            }

            MaintenanceLog.Done(logger, commandType, connectionName, action.Action, action.Target);
            done.Add(action);
        }

        // The first failure keeps its code in front, so a timeout or a lost connection is still read as one.
        return firstFailure is null
            ? GenericResult<MaintenanceOutcome>.Success(new MaintenanceOutcome(done, affected))
            : ConnectionFailures.Caused<MaintenanceOutcome>(
                firstFailure,
                MaintenanceLog.StatementsFailed(logger, commandType, connectionName, failedTargets.Count, rows.Count, string.Join(", ", failedTargets)));
    }

    private static string Text(IDictionary<string, object?> row, string column) =>
        row.TryGetValue(column, out var value) && value is string text ? text : string.Empty;
}
