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

    internal async Task<IGenericResult> Admit(
        PipelineReach reach, IReadOnlyList<string> roles, IReadOnlyCollection<string> permissions, PipelineRunActor actor, IAuthenticationContext? known,
        ILogger logger, CancellationToken cancellationToken)
    {
        var targets = await Written(reach, cancellationToken).ConfigureAwait(false);
        if (!targets.IsSuccess || targets.Value is null)
            return targets;

        if (targets.Value.Count == 0)
            return GenericResult.Success();

        // The identity made for the judgment when it was made there (FDW-8747), so the tenant is read once.
        if (known is not null)
            return await _runWrites.Admit(known, reach.PipelineName, targets.Value, cancellationToken).ConfigureAwait(false);

        var runner = await Identity(reach, roles, permissions, actor, logger, cancellationToken).ConfigureAwait(false);
        return !runner.IsSuccess || runner.Value is null
            ? runner
            : await _runWrites.Admit(runner.Value, reach.PipelineName, targets.Value, cancellationToken).ConfigureAwait(false);
    }

    // Every container the run writes that can have an owner, each once.
    private async Task<IGenericResult<IReadOnlyList<DataStoreRunTarget>>> Written(PipelineReach reach, CancellationToken ct)
    {
        var targets = new List<DataStoreRunTarget>();
        foreach (var container in reach.Containers.Where(container => container.Writes))
        {
            // A store the host declares has no stored rows and so no owners; only a maintenance step writes there (FDW-10373).
            if (container.Maintains)
            {
                var store = await _dataStores.GetReference(container.DataStore, ct).ConfigureAwait(false);
                if (store.IsFailure || store.Value is null)
                    return store.ToNewResult<IReadOnlyList<DataStoreRunTarget>>();

                if (store.Value.DeclaredByHost)
                    continue;
            }

            targets.Add(new DataStoreRunTarget(container.DataStore, container.Path, container.Container));
        }

        foreach (var written in reach.DataSets.Where(dataSet => dataSet.Writes))
        {
            var sources = await Sources(written.Name, ct).ConfigureAwait(false);
            if (!sources.IsSuccess || sources.Value is null)
                return sources.ToNewResult<IReadOnlyList<DataStoreRunTarget>>();

            targets.AddRange(sources.Value.Where(source => !string.IsNullOrWhiteSpace(source.ContainerName))
                .Select(source => new DataStoreRunTarget(source.DataStoreName, source.PathValue, source.ContainerName)));
        }

        foreach (var stage in reach.Stages)
        {
            var beside = await Beside(stage, ct).ConfigureAwait(false);
            if (!beside.IsSuccess || beside.Value is null)
                return beside;

            targets.AddRange(beside.Value);
        }

        return GenericResult<IReadOnlyList<DataStoreRunTarget>>.Success([.. targets.Distinct()]);
    }

    // A stage container sits in the store and path of the load's target: the data set's source, or what the component names.
    private async Task<IGenericResult<IReadOnlyList<DataStoreRunTarget>>> Beside(PipelineStageUse stage, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(stage.DataSetName))
        {
            var sources = await Sources(stage.DataSetName, ct).ConfigureAwait(false);
            return !sources.IsSuccess || sources.Value is null
                ? sources.ToNewResult<IReadOnlyList<DataStoreRunTarget>>()
                : GenericResult<IReadOnlyList<DataStoreRunTarget>>.Success(
                    [.. sources.Value.Select(source => new DataStoreRunTarget(source.DataStoreName, source.PathValue, stage.StageContainer))]);
        }

        return GenericResult<IReadOnlyList<DataStoreRunTarget>>.Success(string.IsNullOrWhiteSpace(stage.DataStoreName)
            ? []
            : [new DataStoreRunTarget(stage.DataStoreName, stage.PathName ?? string.Empty, stage.StageContainer)]);
    }

    private async Task<IGenericResult<IReadOnlyList<DataSetSourceConfiguration>>> Sources(string dataSetName, CancellationToken ct)
    {
        // Record-only: a run reads the data set's sources, not its description; it needs no DescriptionLanguage (FDW-10803). The level and caller are unchanged.
        var dataSet = await _dataSets.Get(dataSetName, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, ct).ConfigureAwait(false);
        return !dataSet.IsSuccess || dataSet.Value is null
            ? dataSet.ToNewResult<IReadOnlyList<DataSetSourceConfiguration>>()
            : GenericResult<IReadOnlyList<DataSetSourceConfiguration>>.Success([.. dataSet.Value.Sources]);
    }

    // The identity the run acts as, made as the executor makes it: the person narrowed to the run's roles, else the pipeline's tenant run.
    internal async Task<IGenericResult<IAuthenticationContext>> Identity(
        PipelineReach reach, IReadOnlyList<string> roles, IReadOnlyCollection<string> permissions, PipelineRunActor actor, ILogger logger,
        CancellationToken ct)
    {
        if (actor.PersonId is not { } person)
        {
            return GenericResult<IAuthenticationContext>.Success(
                new TenantRunAuthenticationContext(reach.PipelineId, reach.PipelineName, actor.TenantId, roles, [.. permissions]));
        }

        var tenant = await _tenants.Get(actor.TenantId, ct).ConfigureAwait(false);
        if (tenant.IsFailure)
            return tenant.ToNewResult<IAuthenticationContext>();

        return tenant.Value is { } read
            ? GenericResult<IAuthenticationContext>.Success(PipelineRunContexts.OfPerson(person, actor.TenantId, read.IsGlobal, roles, permissions))
            : GenericResult<IAuthenticationContext>.Failure(PipelineRunAuthorityLog.RunTenantNotRead(logger, actor.TenantId, reach.PipelineName));
    }
}
