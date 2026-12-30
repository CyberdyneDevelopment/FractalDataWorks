using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Operations.Execution;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Pipelines.Endpoints.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Fdw.Services.Hosts.Abstractions;

namespace Fdw.Services.Pipelines.Endpoints;

/// <summary>
/// Reads the stored runs of <c>etl.PipelineExecution</c> a page at a time, newest first, and counts the runs a filter selects.
/// </summary>
/// <remarks>
/// The page and the count are asked of the database, so the cost of a history read is the rows it returns and not the size of the table. Every read carries the term
/// of the caller's <see cref="ExecutionTenantScope"/>, the reach every other operational read has (<see cref="IExecutionTenantScopes.ToReachRows"/>): the operational store has
/// no row-level security, so the tenant is asked in the read (FDW-9209). The store is the host's and never the request's, so the routes ask for the gateway of the
/// host's own services, which serves a person when the store is only declared (FDW-10431).
/// </remarks>
internal static class PipelineExecutionHistory
{
    private const string CountColumn = "Total";

    private static DataStoreTarget Target(string connection) => new(connection, "etl", "PipelineExecution");

    /// <summary>The tenants whose runs the current caller reaches.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="services">The request's services.</param>
    /// <param name="logger">The logger the endpoint reports through.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The scope; the failure of the read of the reach; or a coded refusal when the caller reaches no tenant's runs.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result<ExecutionTenantScope>> ReachOf<TOwner>(IServiceProvider services, ILogger<TOwner> logger, CancellationToken cancellationToken = default)
    {
        var reach = await services.GetRequiredService<IExecutionTenantScopes>()
            .ToReachRows(services.GetRequiredService<IAuthenticationContextAccessor>().Current, cancellationToken).ConfigureAwait(false);
        if (!reach.HasSucceeded(out var reachValue))
            return reach;

        return reachValue!.ReachesNothing
            ? Failure.From(PipelinesAnswerLog<TOwner>.RunHistoryCallerReachesNoTenant(logger))
            : reach;
    }

    // The caller's own conditions and the term of its reach, both of which a run must meet; no term when the caller reaches every tenant.
    private static FilterExpression? Scoped(IFilterExpression? asked, ExecutionTenantScope scope)
    {
        List<IFilterNode> nodes = [];
        if (asked?.Root is { } given)
            nodes.Add(given);
        if (scope.TenantTerm() is { } term)
            nodes.Add(term);

        return FilterGroup.AllOf(nodes) is { } root ? new FilterExpression { Root = root } : null;
    }

    /// <summary>Reads one page of the runs a filter selects, newest first.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="gateway">The gateway onto the operational store.</param>
    /// <param name="runs">The host's pipeline runs, which name the operational store.</param>
    /// <param name="logger">The logger the endpoint reports through.</param>
    /// <param name="scope">The tenants whose runs the caller reaches.</param>
    /// <param name="filter">Which runs, or nothing for every run the caller reaches.</param>
    /// <param name="skip">How many runs to skip.</param>
    /// <param name="take">How many runs to take.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The page, or the failure of the read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result<IReadOnlyList<PipelineExecutionDbRecord>>> Page<TOwner>(
        IDataGateway gateway, IHostPipelineRuns runs, ILogger<TOwner> logger, ExecutionTenantScope scope, IFilterExpression? filter, int skip, int take, CancellationToken cancellationToken = default)
    {
        if (runs.OperationalConnection is not { Length: > 0 } connection)
            return Failure.From(PipelineEndpointLog<TOwner>.HistoryConnectionNotConfigured(logger));

        var read = await gateway.Execute<IEnumerable<PipelineExecutionDbRecord>>(
            new QueryCommand<PipelineExecutionDbRecord>
            {
                Filter = Scoped(filter, scope),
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
        if (!read.HasSucceeded(out var readValue)) return read.PassUp<IReadOnlyList<PipelineExecutionDbRecord>>();

        return readValue is null
            ? Failure.From(PipelineEndpointLog<TOwner>.HistoryPageReturnedNoResult(logger, skip, take))
            : Result<IReadOnlyList<PipelineExecutionDbRecord>>.Succeeded(readValue.ToList());
    }

    /// <summary>Reads one run by its id, among the runs the caller reaches.</summary>
    /// <param name="gateway">The gateway onto the operational store.</param>
    /// <param name="runs">The host's pipeline runs, which name the operational store.</param>
    /// <param name="logger">The logger the endpoint reports through.</param>
    /// <param name="scope">The tenants whose runs the caller reaches.</param>
    /// <param name="executionId">The run's id.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The run; success with no run when there is none the caller reaches, which answers as a run that does not exist; or the failure of the read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result<PipelineExecutionDbRecord?>> ById(
        IDataGateway gateway, IHostPipelineRuns runs, ILogger<GetPipelineExecutionEndpointBase> logger, ExecutionTenantScope scope, Guid executionId, CancellationToken cancellationToken = default)
    {
        var read = await Page(
            gateway,
            runs,
            logger,
            scope,
            new FilterExpression { Root = new FilterCondition { PropertyName = "Id", Operator = FilterOperators.ByName("Equal"), Value = executionId } },
            0,
            1,
            cancellationToken).ConfigureAwait(false);

        if (!read.HasSucceeded(out var readValue) || readValue is null)
            return read.PassUp<PipelineExecutionDbRecord?>();

        return readValue.FirstOrDefault(run => scope.Reaches(run.TenantId)) is { } found
            ? Result<PipelineExecutionDbRecord?>.Succeeded(found)
            : Result<PipelineExecutionDbRecord?>.NoValue();
    }

    /// <summary>Counts the runs a filter selects.</summary>
    /// <param name="gateway">The gateway onto the operational store.</param>
    /// <param name="runs">The host's pipeline runs, which name the operational store.</param>
    /// <param name="logger">The logger the endpoint reports through.</param>
    /// <param name="scope">The tenants whose runs the caller reaches.</param>
    /// <param name="filter">Which runs, or nothing for every run the caller reaches.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The number of runs, or the failure of the read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result<int>> Count(
        IDataGateway gateway, IHostPipelineRuns runs, ILogger<ListPipelineHistoryEndpointBase> logger, ExecutionTenantScope scope, IFilterExpression? filter, CancellationToken cancellationToken = default)
    {
        if (runs.OperationalConnection is not { Length: > 0 } connection)
            return Failure.From(PipelineEndpointLog<ListPipelineHistoryEndpointBase>.HistoryConnectionNotConfigured(logger));

        var counted = await gateway.Execute<IEnumerable<Dictionary<string, object?>>>(
            new QueryCommand<Dictionary<string, object?>>
            {
                Filter = Scoped(filter, scope),
                Aggregation = new AggregationExpression
                {
                    GroupByFields = [],
                    Aggregations = new Dictionary<string, string>(StringComparer.Ordinal) { [CountColumn] = "COUNT(*)" },
                },
            },
            Target(connection), cancellationToken).ConfigureAwait(false);
        if (!counted.HasSucceeded(out var countedValue)) return counted.PassUp<int>();

        return countedValue?.FirstOrDefault() is { } row && row.TryGetValue(CountColumn, out var total) && total is IConvertible number
            ? Result<int>.Succeeded(checked((int)Convert.ToInt64(number, CultureInfo.InvariantCulture)))
            : Failure.From(PipelineEndpointLog<ListPipelineHistoryEndpointBase>.HistoryCountReturnedNoNumber(logger));
    }
}
