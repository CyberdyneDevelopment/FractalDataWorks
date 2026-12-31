using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging;
using Fdw.Services.Pipelines;

namespace Fdw.Services.Etl.Evaluations;

/// <summary>Reads the current rows of the configuration containers that hold the levels of evaluations on waiting runs and the schedules, for the source and the store of the levels (FDW-3161, FDW-3975).</summary>
internal sealed class WaitEvaluationRows(ILogger<WaitEvaluationRows> logger)
{
    /// <summary>The configuration path of the container that holds the levels.</summary>
    public const string PathName = "pipe";

    /// <summary>The container that holds the level each owner states.</summary>
    public const string LevelContainer = "WaitEvaluationLevel";

    /// <summary>The configuration path of the schedules.</summary>
    public const string SchedulePath = "sched";

    /// <summary>The container that holds the schedules, by name.</summary>
    public const string ScheduleContainer = "Schedule";

    /// <summary>Reads the rows of a container that are current and not deleted.</summary>
    /// <typeparam name="T">The row type.</typeparam>
    /// <param name="gateway">The configuration gateway.</param>
    /// <param name="path">The configuration path.</param>
    /// <param name="container">The container.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The rows; a failure naming the container when they cannot be read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<T>>> Active<T>(IConfigurationGateway gateway, string path, string container, CancellationToken cancellationToken)
        where T : class
    {
        var result = await gateway
            .Execute<IEnumerable<T>>(
                new QueryCommand<T> { Filter = ActiveRows() }, new DataStoreTarget(PipelineTypes.ConfigurationConnection, path, container), cancellationToken)
            .ConfigureAwait(false);
        if (result.IsCancelled)
        {
            return result.PassUp<IReadOnlyList<T>>();
        }

        return !result.HasSucceeded(out var resultValue) || resultValue is null
            ? result.Caused(WaitEvaluationLog<WaitEvaluationRows>.RowsNotRead(logger, container, result.CurrentMessage)).PassUp<IReadOnlyList<T>>()
            : Result<IReadOnlyList<T>>.Succeeded([.. resultValue]);
    }

    /// <summary>Whether a row belongs to an owner: the same kind and the same name (names are compared without regard to case).</summary>
    /// <param name="kind">The owner kind.</param>
    /// <param name="name">The owner name; none for the server.</param>
    /// <param name="rowKind">The owner kind the row states.</param>
    /// <param name="rowName">The owner name the row states.</param>
    /// <returns>True when the row belongs to the owner.</returns>
    public static bool Owns(string kind, string? name, string rowKind, string? rowName) =>
        string.Equals(kind, rowKind, StringComparison.Ordinal) && string.Equals(name, rowName, StringComparison.OrdinalIgnoreCase);

    /// <summary>Gets the target of one of the containers that hold evaluations.</summary>
    /// <param name="container">The container.</param>
    /// <returns>The target.</returns>
    public static DataStoreTarget Target(string container) => new(PipelineTypes.ConfigurationConnection, PathName, container);

    /// <summary>Retires rows of a container, each by its own logical Id (a retire command takes the key values of one row).</summary>
    /// <param name="gateway">The configuration gateway.</param>
    /// <param name="container">The container.</param>
    /// <param name="ids">The logical Ids of the rows.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success when every row is retired; the first failure otherwise.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result> Retire(IConfigurationGateway gateway, string container, List<Guid> ids, CancellationToken cancellationToken)
    {
        foreach (var id in ids)
        {
            var retired = await gateway.Execute<ConfigurationWriteResult>(
                new ConfigurationRetireCommand((KeyTypeBase)KeyTypes.ByName("Logical"), [id], markDeleted: true), Target(container), cancellationToken).ConfigureAwait(false);
            if (!retired.HasSucceeded(out _))
            {
                return retired.PassUp();
            }
        }

        return Result.Succeeded();
    }

    /// <summary>Reads the current level rows.</summary>
    /// <param name="gateway">The configuration gateway.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The level each owner states; a failure when the rows cannot be read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<IReadOnlyList<WaitEvaluationLevelRecord>>> Levels(IConfigurationGateway gateway, CancellationToken cancellationToken) =>
        Active<WaitEvaluationLevelRecord>(gateway, PathName, LevelContainer, cancellationToken);

    private static FilterExpression ActiveRows()
    {
        var equal = FilterOperators.ByName("Equal");
        return new FilterExpression
        {
            Root = new FilterGroup
            {
                Operator = LogicalOperator.And,
                Nodes =
                [
                    new FilterCondition { PropertyName = "IsCurrent", Operator = equal, Value = true },
                    new FilterCondition { PropertyName = "IsDeleted", Operator = equal, Value = false },
                ],
            },
        };
    }
}
