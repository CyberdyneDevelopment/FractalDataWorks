using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Etl.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// The owners' part of a run's start judgment (FDW-8482): every container the run writes, judged at its owner's scope as the identity the run acts
/// with. <see cref="PipelineRunAuthority"/> asks it after the run's roles were found to reach everything the pipeline reaches.
/// </summary>
/// <remarks>
/// A run writes the containers its components name, the source of each data set it writes, and the stage containers of its loads. An Execute SQL
/// step states no container, so what its statement writes is not judged here.
/// </remarks>
internal sealed class PipelineRunWriteAdmission
{
    private readonly IDataSetConfigurationProvider _dataSets;
    private readonly IDataStoreProvider _dataStores;
    private readonly IDataStoreRunWrites _runWrites;
    private readonly ITenantProvider _tenants;

    internal PipelineRunWriteAdmission(
        IDataSetConfigurationProvider dataSets, IDataStoreProvider dataStores, IDataStoreRunWrites runWrites, ITenantProvider tenants)
    {
        _dataSets = dataSets;
        _dataStores = dataStores;
        _runWrites = runWrites;
        _tenants = tenants;
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal async Task<Result> Admit<TOwner>(
        PipelineReach reach, IReadOnlyList<string> roles, IReadOnlyCollection<string> permissions, PipelineRunActor actor, IAuthenticationContext? known,
        ILogger<TOwner> logger, CancellationToken cancellationToken)
    {
        var targets = await Written(reach, cancellationToken).ConfigureAwait(false);
        if (!targets.HasSucceeded(out var targetsValue) || targetsValue is null)
            return targets.PassUp();

        if (targetsValue.Count == 0)
            return Result.Succeeded();

        // The identity made for the judgment when it was made there (FDW-8747), so the tenant is read once.
        if (known is not null)
            return await _runWrites.Admit(known, reach.PipelineName, targetsValue, cancellationToken).ConfigureAwait(false);

        var runner = await Identity(reach, roles, permissions, actor, logger, cancellationToken).ConfigureAwait(false);
        return !runner.HasSucceeded(out var runnerValue) || runnerValue is null
            ? runner.PassUp()
            : await _runWrites.Admit(runnerValue, reach.PipelineName, targetsValue, cancellationToken).ConfigureAwait(false);
    }

    // Every container the run writes that can have an owner, each once.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<DataStoreRunTarget>>> Written(PipelineReach reach, CancellationToken ct)
    {
        var targets = new List<DataStoreRunTarget>();
        foreach (var container in reach.Containers.Where(container => container.Writes))
        {
            // A store the host declares has no stored rows and so no owners; only a maintenance step writes there (FDW-10373).
            if (container.Maintains)
            {
                var store = await _dataStores.GetReference(container.DataStore, ct).ConfigureAwait(false);
                if (!store.HasSucceeded(out var storeValue) || storeValue is null)
                    return store.PassUp<IReadOnlyList<DataStoreRunTarget>>();

                if (storeValue.DeclaredByHost)
                    continue;
            }

            targets.Add(new DataStoreRunTarget(container.DataStore, container.Path, container.Container));
        }

        foreach (var written in reach.DataSets.Where(dataSet => dataSet.Writes))
        {
            var sources = await Sources(written.Name, ct).ConfigureAwait(false);
            if (!sources.HasSucceeded(out var sourcesValue) || sourcesValue is null)
                return sources.PassUp<IReadOnlyList<DataStoreRunTarget>>();

            targets.AddRange(sourcesValue.Where(source => !string.IsNullOrWhiteSpace(source.ContainerName))
                .Select(source => new DataStoreRunTarget(source.DataStoreName, source.PathValue, source.ContainerName)));
        }

        foreach (var stage in reach.Stages)
        {
            var beside = await Beside(stage, ct).ConfigureAwait(false);
            if (!beside.HasSucceeded(out var besideValue) || besideValue is null)
                return beside;

            targets.AddRange(besideValue);
        }

        return Result<IReadOnlyList<DataStoreRunTarget>>.Succeeded([.. targets.Distinct()]);
    }

    // A stage container sits in the store and path of the load's target: the data set's source, or what the component names.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<DataStoreRunTarget>>> Beside(PipelineStageUse stage, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(stage.DataSetName))
        {
            var sources = await Sources(stage.DataSetName, ct).ConfigureAwait(false);
            return !sources.HasSucceeded(out var sourcesValue) || sourcesValue is null
                ? sources.PassUp<IReadOnlyList<DataStoreRunTarget>>()
                : Result<IReadOnlyList<DataStoreRunTarget>>.Succeeded([.. sourcesValue.Select(source => new DataStoreRunTarget(source.DataStoreName, source.PathValue, stage.StageContainer))]);
        }

        return Result<IReadOnlyList<DataStoreRunTarget>>.Succeeded(string.IsNullOrWhiteSpace(stage.DataStoreName)
            ? []
            : [new DataStoreRunTarget(stage.DataStoreName, stage.PathName ?? string.Empty, stage.StageContainer)]);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<DataSetSourceConfiguration>>> Sources(string dataSetName, CancellationToken ct)
    {
        // Record-only: a run reads the data set's sources, not its description; it needs no DescriptionLanguage (FDW-10803). The level and caller are unchanged.
        var dataSet = await _dataSets.Get(dataSetName, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, ct).ConfigureAwait(false);
        return !dataSet.HasSucceeded(out var dataSetValue) || dataSetValue is null
            ? dataSet.PassUp<IReadOnlyList<DataSetSourceConfiguration>>()
            : Result<IReadOnlyList<DataSetSourceConfiguration>>.Succeeded([.. dataSetValue.Sources]);
    }

    // The identity the run acts as, made as the executor makes it: the person narrowed to the run's roles, else the pipeline's tenant run.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal async Task<Result<IAuthenticationContext>> Identity<TOwner>(
        PipelineReach reach, IReadOnlyList<string> roles, IReadOnlyCollection<string> permissions, PipelineRunActor actor, ILogger<TOwner> logger,
        CancellationToken ct)
    {
        if (actor.PersonId is not { } person)
        {
            return Result<IAuthenticationContext>.Succeeded(new TenantRunAuthenticationContext(reach.PipelineId, reach.PipelineName, actor.TenantId, roles, [.. permissions]));
        }

        var tenant = await _tenants.Get(actor.TenantId, ct).ConfigureAwait(false);
        if (!tenant.HasSucceeded(out var tenantValue))
            return tenant.PassUp<IAuthenticationContext>();

        return tenantValue is { } read
            ? Result<IAuthenticationContext>.Succeeded(PipelineRunContexts.OfPerson(person, actor.TenantId, read.IsGlobal, roles, permissions))
            : Failure.From(PipelineRunAuthorityLog<TOwner>.RunTenantNotRead(logger, actor.TenantId, reach.PipelineName));
    }
}
