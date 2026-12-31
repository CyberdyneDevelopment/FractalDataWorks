using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Extensions;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;

namespace Fdw.Services.Etl.Execution;

/// <summary>The rows of a pipeline run in the operational store (FDW-10509).</summary>
internal static class PipelineRunRows
{
    private const string PathName = "etl";
    private const string HistoryContainer = "PipelineExecution";
    private const string RequestContainer = "PipelineRunRequest";

    /// <summary>Ends a run's history row and removes its stored request.</summary>
    /// <param name="unit">The open transaction.</param>
    /// <param name="store">The operational store.</param>
    /// <param name="executionId">The run.</param>
    /// <param name="ended">The end of the run.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success, or the failed write.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result> End(IDataGatewayTransaction unit, string store, Guid executionId, ExecutionUpdateRecord ended, CancellationToken cancellationToken)
    {
        var history = await unit.Execute<int>(
            Update.In<ExecutionUpdateRecord>(HistoryContainer).DataStore(store).Path(PathName).Where("Id", executionId).Value(ended), cancellationToken).ConfigureAwait(false);
        if (!history.IsSuccess)
            return history.PassUp();

        var request = await unit.Execute<int>(
            Delete.From(RequestContainer).DataStore(store).Path(PathName).Where("ExecutionId", executionId).Build(), cancellationToken).ConfigureAwait(false);
        return request.WithoutValue();
    }
}
