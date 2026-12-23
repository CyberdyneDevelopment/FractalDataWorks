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

    private const string RunningName = "PipelineName";

    private static DataStoreTarget Target(string connection) => new(connection, "etl", "PipelineExecution");

    /// <summary>The tenants whose runs the current caller reaches.</summary>
    /// <param name="services">The request's services.</param>
    /// <param name="logger">The logger the endpoint reports through.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The scope; the failure of the read of the reach; or a coded refusal when the caller reaches no tenant's runs.</returns>
    internal static async Task<IGenericResult<ExecutionTenantScope>> ReachOf(IServiceProvider services, ILogger logger, CancellationToken cancellationToken = default)
    {
        var reach = await services.GetRequiredService<IExecutionTenantScopes>()
            .ToReachRows(services.GetRequiredService<IAuthenticationContextAccessor>().Current, cancellationToken).ConfigureAwait(false);
        if (reach.IsFailure)
            return reach;

        return reach.Value!.ReachesNothing
            ? GenericResult<ExecutionTenantScope>.Failure(PipelinesAnswerLog.RunHistoryCallerReachesNoTenant(logger))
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
    /// <param name="gateway">The gateway onto the operational store.</param>
    /// <param name="runs">The host's pipeline runs, which name the operational store.</param>
    /// <param name="logger">The logger the endpoint reports through.</param>
    /// <param name="scope">The tenants whose runs the caller reaches.</param>
    /// <param name="filter">Which runs, or nothing for every run the caller reaches.</param>
    /// <param name="skip">How many runs to skip.</param>
    /// <param name="take">How many runs to take.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The page, or the failure of the read.</returns>
    internal static async Task<IGenericResult<IReadOnlyList<PipelineExecutionDbRecord>>> Page(
        IDataGateway gateway, IHostPipelineRuns runs, ILogger logger, ExecutionTenantScope scope, IFilterExpression? filter, int skip, int take, CancellationToken cancellationToken = default)
    {
        if (runs.OperationalConnection is not { Length: > 0 } connection)
            return GenericResult<IReadOnlyList<PipelineExecutionDbRecord>>.Failure(PipelineEndpointLog.HistoryConnectionNotConfigured(logger));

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
        if (read.IsFailure) return read.ToNewResult<IReadOnlyList<PipelineExecutionDbRecord>>();

        return read.Value is null
            ? GenericResult<IReadOnlyList<PipelineExecutionDbRecord>>.Failure(PipelineEndpointLog.HistoryPageReturnedNoResult(logger, skip, take))
            : GenericResult<IReadOnlyList<PipelineExecutionDbRecord>>.Success(read.Value.ToList());
    }

    /// <summary>Reads one run by its id, among the runs the caller reaches.</summary>
    /// <param name="gateway">The gateway onto the operational store.</param>
    /// <param name="runs">The host's pipeline runs, which name the operational store.</param>
    /// <param name="logger">The logger the endpoint reports through.</param>
    /// <param name="scope">The tenants whose runs the caller reaches.</param>
    /// <param name="executionId">The run's id.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The run; success with no run when there is none the caller reaches, which answers as a run that does not exist; or the failure of the read.</returns>
    internal static async Task<IGenericResult<PipelineExecutionDbRecord?>> ById(
        IDataGateway gateway, IHostPipelineRuns runs, ILogger logger, ExecutionTenantScope scope, Guid executionId, CancellationToken cancellationToken = default)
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

        return read.IsFailure || read.Value is null
            ? read.ToNewResult<PipelineExecutionDbRecord?>()
            : GenericResult<PipelineExecutionDbRecord?>.Success(read.Value.FirstOrDefault(run => scope.Reaches(run.TenantId)));
    }

    /// <summary>
    /// The names of the pipelines that have a run stored as Running (FDW-8711): one grouped read, so its size is the number of pipelines running and not
    /// the number of runs stored.
    /// </summary>
    /// <param name="gateway">The gateway onto the operational store.</param>
    /// <param name="runs">The host's pipeline runs, which name the operational store.</param>
    /// <param name="logger">The logger the endpoint reports through.</param>
    /// <param name="scope">The tenants whose runs the caller reaches.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The names, compared without case, or the failure of the read.</returns>
    internal static async Task<IGenericResult<IReadOnlySet<string>>> RunningPipelines(
        IDataGateway gateway, IHostPipelineRuns runs, ILogger logger, ExecutionTenantScope scope, CancellationToken cancellationToken = default)
    {
        if (runs.OperationalConnection is not { Length: > 0 } connection)
            return GenericResult<IReadOnlySet<string>>.Failure(PipelineEndpointLog.HistoryConnectionNotConfigured(logger));

        var read = await gateway.Execute<IEnumerable<Dictionary<string, object?>>>(
            new QueryCommand<Dictionary<string, object?>>
            {
                Filter = Scoped(
                    new FilterExpression { Root = new FilterCondition { PropertyName = "Status", Operator = FilterOperators.ByName("Equal"), Value = "Running" } },
                    scope),
                Aggregation = new AggregationExpression
                {
                    GroupByFields = [RunningName],
                    Aggregations = new Dictionary<string, string>(StringComparer.Ordinal) { [CountColumn] = "COUNT(*)" },
                },
            },
            Target(connection), cancellationToken).ConfigureAwait(false);
        if (read.IsFailure) return read.ToNewResult<IReadOnlySet<string>>();

        if (read.Value is not { } rows)
            return GenericResult<IReadOnlySet<string>>.Failure(PipelineEndpointLog.RunningPipelinesReturnedNoResult(logger));

        return GenericResult<IReadOnlySet<string>>.Success(
            rows.Select(row => row.TryGetValue(RunningName, out var name) ? name as string : null).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>Counts the runs a filter selects.</summary>
    /// <param name="gateway">The gateway onto the operational store.</param>
    /// <param name="runs">The host's pipeline runs, which name the operational store.</param>
    /// <param name="logger">The logger the endpoint reports through.</param>
    /// <param name="scope">The tenants whose runs the caller reaches.</param>
    /// <param name="filter">Which runs, or nothing for every run the caller reaches.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The number of runs, or the failure of the read.</returns>
    internal static async Task<IGenericResult<int>> Count(
        IDataGateway gateway, IHostPipelineRuns runs, ILogger logger, ExecutionTenantScope scope, IFilterExpression? filter, CancellationToken cancellationToken = default)
    {
        if (runs.OperationalConnection is not { Length: > 0 } connection)
            return GenericResult<int>.Failure(PipelineEndpointLog.HistoryConnectionNotConfigured(logger));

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
        if (counted.IsFailure) return counted.ToNewResult<int>();

        return counted.Value?.FirstOrDefault() is { } row && row.TryGetValue(CountColumn, out var total) && total is IConvertible number
            ? GenericResult<int>.Success(checked((int)Convert.ToInt64(number, CultureInfo.InvariantCulture)))
            : GenericResult<int>.Failure(PipelineEndpointLog.HistoryCountReturnedNoNumber(logger));
    }
}
