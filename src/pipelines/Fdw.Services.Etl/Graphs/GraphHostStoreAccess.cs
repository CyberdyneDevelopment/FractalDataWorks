using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Abstractions.Flow;
using Fdw.Services.Etl.Results;
using Fdw.Services.EtlGateway;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Graphs;

/// <summary>Checks who may save a graph that maintains a data store the host declares (FDW-10466).</summary>
/// <remarks>
/// The rule is <see cref="HostStoreMaintenance"/>, which the start of a run and the ETL gateway use too. A store that a run parameter supplies is not
/// known here; the start of the run checks it.
/// </remarks>
public sealed class GraphHostStoreAccess
{
    private readonly IDataStoreProvider _dataStores;
    private readonly IAuthenticationContext? _caller;

    /// <summary>Initializes a new instance of the <see cref="GraphHostStoreAccess"/> class.</summary>
    /// <param name="dataStores">The data stores, read for whether the host declares one.</param>
    /// <param name="caller">The caller who saves.</param>
    public GraphHostStoreAccess(IDataStoreProvider dataStores, IAuthenticationContext? caller)
    {
        _dataStores = dataStores;
        _caller = caller;
    }

    /// <summary>Checks a graph.</summary>
    /// <param name="graph">The graph to save.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>Success, a Forbidden failure with the steps and the store, or the failure of a read.</returns>
    [ReturnsResultCodes(100002)]
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Check(GraphPipelineConfiguration graph, ILogger logger, CancellationToken cancellationToken = default)
    {
        if (HostStoreMaintenance.May(_caller))
        {
            return Result.Succeeded();
        }

        var maintained = graph.Components
            .Where(component => ComponentTypes.ByName(component.ComponentType) is IMaintenanceComponentType && !string.IsNullOrWhiteSpace(component.DataStoreName))
            .GroupBy(component => component.DataStoreName!, StringComparer.OrdinalIgnoreCase);
        foreach (var steps in maintained)
        {
            var store = await _dataStores.GetReference(steps.Key, cancellationToken).ConfigureAwait(false);
            if (store.IsCancelled)
            {
                return store.PassUp();
            }

            if (store.IsFailure && !FailureCategory.IsMissing(store))
            {
                return store.PassUp();
            }

            // A store that is not found is not the host's.
            if (store.HasSucceeded(out var reference) && reference is { DeclaredByHost: true })
            {
                return Failure.From(
                    EtlResultCodes.ByName("HostStoreMaintenanceNotPermitted"),
                    logger,
                    ResultDetails.Create(
                        "Reason",
                        $"Pipeline '{graph.Name}' holds maintenance steps in {string.Join(", ", steps.Select(step => $"'{step.Name}'"))}: {HostStoreMaintenance.Refusal(steps.Key)}"));
            }
        }

        return Result.Succeeded();
    }
}
