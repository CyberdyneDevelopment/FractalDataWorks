using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Logging;
using Fdw.Services.Etl.Tracking;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// Reads how a pipeline's runs ended, newest first, for the failure rule (FDW-3864). A run that succeeded ends the count; a failed run counts unless the kind of its failure
/// (the <c>run.failed</c> event of FDW-3862) says it is transient, refused or not counted (a cancel is never counted, FDW-6065); a failed run that recorded no kind (one from before the kind was recorded) counts as unclassified and is logged; a run that is still running, was cancelled or was interrupted is not asked for (FDW-10851); a run that timed out is read as such, and whether it counts is the evaluation's to say (FDW-4278).
/// </summary>
public static class PipelineRunOutcomeReader
{
    private const string SucceededStatus = "Succeeded";
    private const string FailedStatus = "Failed";
    private const string TimedOutStatus = "TimedOut";

    // The runs that are asked of the store, so that an empty page means there are no more (FDW-10851).
    private static readonly IReadOnlyList<object?> EndedStatuses = [SucceededStatus, FailedStatus, TimedOutStatus];

    private static DataStoreTarget Target(string connection) => new(connection, "etl", "PipelineExecution");

    /// <summary>Reads one page of the pipeline's runs that succeeded, failed or timed out, in one tenant: another tenant may have a pipeline of the same name.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="gateway">The gateway that reads the operational store.</param>
    /// <param name="tracker">The execution tracker whose events carry the failure kinds.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="connection">The operational connection name.</param>
    /// <param name="tenantId">The tenant whose runs are read.</param>
    /// <param name="pipelineName">The pipeline.</param>
    /// <param name="skip">How many of the newest runs to skip.</param>
    /// <param name="take">How many runs to read.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The runs, newest first; empty when there are no more.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<IReadOnlyList<PipelineRunOutcome>>> Page<TOwner>(
        IDataGateway gateway, IExecutionTracker tracker, ILogger<TOwner> logger, string connection, Guid tenantId, string pipelineName, int skip, int take, CancellationToken cancellationToken = default)
    {
        var read = await gateway.Execute<IEnumerable<Dictionary<string, object?>>>(
            new QueryCommand<Dictionary<string, object?>>
            {
                Filter = new FilterExpression
                {
                    Root = new FilterGroup
                    {
                        Operator = LogicalOperator.And,
                        Nodes =
                        [
                            new FilterCondition { PropertyName = "TenantId", Operator = FilterOperators.ByName("Equal"), Value = tenantId },
                            new FilterCondition { PropertyName = "PipelineName", Operator = FilterOperators.ByName("Equal"), Value = pipelineName },
                            new FilterCondition { PropertyName = "Status", Operator = FilterOperators.ByName("In"), Value = EndedStatuses },
                        ],
                    },
                },
                Ordering = new OrderingExpression
                {
                    OrderedFields =
                    [
                        new OrderedField { PropertyName = "StartedAt", Direction = SortDirections.ByName("Descending") },
                        new OrderedField { PropertyName = "Id", Direction = SortDirections.ByName("Descending") },
                    ],
                },
                Paging = new PagingExpression { Skip = skip, Take = take },
            },
            Target(connection), cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is null)
        {
            return read.PassUp<IReadOnlyList<PipelineRunOutcome>>();
        }

        var outcomes = new List<PipelineRunOutcome>();
        foreach (var row in readValue)
        {
            var outcome = await Outcome(tracker, logger, pipelineName, row, (string)row["Status"]!, cancellationToken).ConfigureAwait(false);
            if (!outcome.HasSucceeded(out var outcomeValue) || outcomeValue is null)
            {
                return outcome.PassUp<IReadOnlyList<PipelineRunOutcome>>();
            }

            outcomes.Add(outcomeValue);
        }

        return Result<IReadOnlyList<PipelineRunOutcome>>.Succeeded(outcomes);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<PipelineRunOutcome>> Outcome<TOwner>(
        IExecutionTracker tracker, ILogger<TOwner> logger, string pipelineName, Dictionary<string, object?> row, string status, CancellationToken cancellationToken)
    {
        var id = (Guid)Convert.ChangeType(row["Id"]!, typeof(Guid), CultureInfo.InvariantCulture);
        if (!row.TryGetValue("CompletedAt", out var completed) || completed is null)
        {
            return Failure.From(PipelineFailureRuleLog<TOwner>.RunTimeMissing(logger, id, pipelineName, status));
        }

        var at = ToOffset(completed);
        if (string.Equals(status, SucceededStatus, StringComparison.Ordinal))
        {
            return Result<PipelineRunOutcome>.Succeeded(new PipelineRunOutcome(id, at, true, false, null, null, null));
        }

        // A run that passed its time limit has no run.failed event (it did not fail): it is read as timed out, and the evaluation that reads it says whether it counts (FDW-4278).
        if (string.Equals(status, TimedOutStatus, StringComparison.Ordinal))
        {
            return Result<PipelineRunOutcome>.Succeeded(new PipelineRunOutcome(id, at, false, false, null, TimedOutStatus, null, true));
        }

        var events = await tracker.GetEvents(id, cancellationToken).ConfigureAwait(false);
        if (!events.HasSucceeded(out var eventsValue) || eventsValue is null)
        {
            return events.PassUp<PipelineRunOutcome>();
        }

        var kind = eventsValue.LastOrDefault(candidate => string.Equals(candidate.EventType, RunFailureClassification.Event, StringComparison.Ordinal));
        if (kind?.Data is null)
        {
            PipelineFailureRuleLog<TOwner>.RunKindMissing(logger, id, pipelineName);
            return Result<PipelineRunOutcome>.Succeeded(new PipelineRunOutcome(id, at, false, true, null, null, null));
        }

        return Result<PipelineRunOutcome>.Succeeded(FailedOutcome(id, at, kind.Data));
    }

    // A failed run read by the kind it recorded: whether it counts, its category and code, and the connection it names.
    private static PipelineRunOutcome FailedOutcome(Guid id, DateTimeOffset at, IReadOnlyDictionary<string, object?> kind)
    {
        var transient = EventValues.Flag(kind, "transient") is true;

        // Why a refused run does not count (FDW-4005): a refusal by the state of something the run uses is not the pipeline's own fault, so it is neither counted nor a reset, as a transient one.
        var refused = EventValues.Flag(kind, "refused") is true;

        // Why the counted key as well (FDW-6065): a run whose kind says an evaluation does not count it (a cancel, a throttled call) is not counted. A kind recorded before the
        // key existed states none, and is read by its refused key alone, as it was written.
        var notCounted = EventValues.Flag(kind, "counted") is false;
        return new PipelineRunOutcome(
            id, at, false, !transient && !refused && !notCounted, EventValues.Text(kind, "category"), EventValues.Text(kind, "code"), ConnectionOf(kind));
    }

    private static DateTimeOffset ToOffset(object? value) =>
        RunTimeShapes.All().FirstOrDefault(shape => shape.Matches(value)) is { } matched && value is not null
            ? matched.ToOffset(value)
            : throw new ArgumentException($"A run time of type {value?.GetType().Name} cannot be read.", nameof(value));

    // The connection a failed run recorded; a run that recorded none, or text that is not an Id, has none.
    private static Guid? ConnectionOf(IReadOnlyDictionary<string, object?> data) =>
        Guid.TryParse(EventValues.Text(data, "connectionId"), out var id) ? id : null;
}
