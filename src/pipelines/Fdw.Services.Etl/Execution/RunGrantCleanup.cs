using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Extensions;
using Fdw.Data;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Abstractions.AnswerRequests;
using Fdw.Services.Etl.Execution.Answering;
using Fdw.Services.Etl.Logging;
using Fdw.Services.Hosts.Abstractions;
using Fdw.Services.Pipelines;
using Fdw.Services.Settings;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// Removes the grants that ended or were revoked longer ago than the setting <see cref="SettingDefinitions.RunGrantRetentionSeconds"/>, with their permissions. A grant that a schedule names, or an answer
/// request that may still be answered or started, stays however old it is, so what uses it can still say that it ended. Nothing is removed while the setting is not set, and nothing of a tenant is removed
/// when it cannot be read whether something still names its grants.
/// </summary>
public sealed class RunGrantCleanup
{
    private const string PathName = "pipe";
    private const string GrantContainerName = "RunGrant";
    private const string PermissionContainerName = "RunGrantPermission";
    private const string SchedulePathName = "sched";
    private const string ScheduleContainerName = "ScheduleConfiguration";
    private const string RequestPathName = "etl";
    private const string RequestContainerName = "PipelineAnswerRequest";

    // How many grants one read of their users and one transaction take.
    private const int AtOnce = 100;

    private readonly IConfigurationGatewayProvider _configuration;
    private readonly IDataGatewayProvider _gateways;
    private readonly IEffectiveSettingsProvider _settings;
    private readonly IHostPipelineRuns _pipelineRuns;
    private readonly IAuthenticationContextAccessor _authentication;
    private readonly TimeProvider _time;
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="RunGrantCleanup"/> class.</summary>
    /// <param name="configuration">Gives the platform's configuration gateway, which holds the grants and the schedules.</param>
    /// <param name="gateways">Gives the data gateway the answer requests are read through.</param>
    /// <param name="settings">Reads how long an ended grant is kept.</param>
    /// <param name="pipelineRuns">The host's pipeline runs, which name the operational store.</param>
    /// <param name="authentication">Takes the platform's identity to find the grants, and each tenant's to remove its own.</param>
    /// <param name="time">The clock.</param>
    /// <param name="logger">The logger.</param>
    public RunGrantCleanup(
        IConfigurationGatewayProvider configuration, IDataGatewayProvider gateways, IEffectiveSettingsProvider settings, IHostPipelineRuns pipelineRuns, IAuthenticationContextAccessor authentication,
        TimeProvider time, ILogger<RunGrantCleanup>? logger = null)
    {
        _configuration = configuration;
        _gateways = gateways;
        _settings = settings;
        _pipelineRuns = pipelineRuns;
        _authentication = authentication;
        _time = time;
        _logger = logger ?? NullLogger<RunGrantCleanup>.Instance;
    }

    /// <summary>Removes the grants that are past their time and that nothing names any more.</summary>
    /// <param name="cancellationToken">Ends the pass.</param>
    /// <returns>How many grants were removed; or the failure that stopped the pass. What was removed before it stays removed.</returns>
    public async Task<IGenericResult<int>> Remove(CancellationToken cancellationToken = default)
    {
        IReadOnlyList<EndedRunGrantRecord> ended;
        using (new SystemAuthenticationContextScope(_authentication))
        {
            var kept = await _settings.Read<int>(SettingDefinitions.RunGrantRetentionSeconds, null, null, cancellationToken).ConfigureAwait(false);
            if (kept.IsFailure || kept.Value is not { } stated)
            {
                return kept.ToNewResult<int>();
            }

            if (!stated.TryGetValue(out var retention) || retention <= 0)
            {
                RunGrantLog.RetentionNotSet(_logger, SettingDefinitions.RunGrantRetentionSeconds);
                return GenericResult<int>.Success(0);
            }

            var read = await Ended(_time.GetUtcNow().AddSeconds(-retention), cancellationToken).ConfigureAwait(false);
            if (read.IsFailure || read.Value is not { } found)
            {
                return read.ToNewResult<int>();
            }

            ended = found;
        }

        var removed = 0;
        foreach (var tenant in ended.GroupBy(grant => grant.TenantId))
        {
            using var own = new SystemAuthenticationContextScope(_authentication, tenant.Key);
            foreach (var grants in tenant.Select(grant => grant.Id).Distinct().Chunk(AtOnce))
            {
                var done = await RemoveUnnamed(grants, cancellationToken).ConfigureAwait(false);
                if (done.IsFailure)
                {
                    return done;
                }

                removed += done.Value;
            }
        }

        RunGrantLog.EndedRemoved(_logger, removed, ended.Count);
        return GenericResult<int>.Success(removed);
    }

    // The grants whose time ran out before the oldest one kept, and those revoked before it.
    private async Task<IGenericResult<IReadOnlyList<EndedRunGrantRecord>>> Ended(DateTimeOffset oldest, CancellationToken cancellationToken)
    {
        var gateway = _configuration.Get(PlatformConnection.Name);
        if (gateway.IsFailure || gateway.Value is not { } platform)
        {
            return gateway.ToNewResult<IReadOnlyList<EndedRunGrantRecord>>();
        }

        var before = FilterOperators.ByName("LessThan");
        List<EndedRunGrantRecord> found = [];
        foreach (var query in new[]
        {
            Query.From<EndedRunGrantRecord>(PlatformConnection.Name, PathName, GrantContainerName).Where("IsCurrent", true).Where("ExpiresAt", before, oldest).Build(),
            Query.From<EndedRunGrantRecord>(PlatformConnection.Name, PathName, GrantContainerName).Where("IsCurrent", true).Where("IsDeleted", true).Where("ModifyDate", before, oldest).Build(),
        })
        {
            var rows = await platform.Execute<IEnumerable<EndedRunGrantRecord>>(query, cancellationToken).ConfigureAwait(false);
            if (rows.IsFailure || rows.Value is null)
            {
                return GenericResult<IReadOnlyList<EndedRunGrantRecord>>.Failure(RunGrantLog.CleanupFailed(_logger, "the ended grants could not be read", rows.CurrentMessage));
            }

            found.AddRange(rows.Value);
        }

        return GenericResult<IReadOnlyList<EndedRunGrantRecord>>.Success([.. found.DistinctBy(grant => grant.Id)]);
    }

    // Removes those of the grants that nothing names, each with every version of it and all its permissions, in one transaction.
    private async Task<IGenericResult<int>> RemoveUnnamed(IReadOnlyList<Guid> grants, CancellationToken cancellationToken)
    {
        var named = await Named(grants, cancellationToken).ConfigureAwait(false);
        if (named.IsFailure || named.Value is not { } users)
        {
            return named.ToNewResult<int>();
        }

        var unnamed = grants.Where(grant => !users.Contains(grant)).Cast<object?>().ToList();
        if (unnamed.Count == 0)
        {
            return GenericResult<int>.Success(0);
        }

        var gateway = _configuration.Get(PlatformConnection.Name);
        if (gateway.IsFailure || gateway.Value is not { } platform)
        {
            return gateway.ToNewResult<int>();
        }

        var begun = await platform.BeginTransaction(PlatformConnection.Name, cancellationToken).ConfigureAwait(false);
        if (begun.IsFailure || begun.Value is not { } transaction)
        {
            return begun.ToNewResult<int>();
        }

        await using (transaction.ConfigureAwait(false))
        {
            foreach (var (container, field) in new[] { (PermissionContainerName, "GrantId"), (GrantContainerName, "Id") })
            {
                var delete = Delete.From(container).DataStore(PlatformConnection.Name).Path(PathName).Where(field, FilterOperators.ByName("In"), unnamed).Build();
                var deleted = await transaction.Execute<int>(delete.Command, delete.Target, cancellationToken).ConfigureAwait(false);
                if (deleted.IsFailure)
                {
                    return GenericResult<int>.Failure(RunGrantLog.CleanupFailed(_logger, "the ended grants could not be removed", deleted.CurrentMessage));
                }
            }

            var committed = await transaction.Commit(cancellationToken).ConfigureAwait(false);
            return committed.IsFailure
                ? GenericResult<int>.Failure(RunGrantLog.CleanupFailed(_logger, "the removal of the ended grants could not be committed", committed.CurrentMessage))
                : GenericResult<int>.Success(unnamed.Count);
        }
    }

    // Which of the grants a current schedule names, or an answer request that somebody may still answer or whose start is owed.
    private async Task<IGenericResult<IReadOnlySet<Guid>>> Named(IReadOnlyList<Guid> grants, CancellationToken cancellationToken)
    {
        if (_pipelineRuns.OperationalConnection is not { Length: > 0 } store)
        {
            return GenericResult<IReadOnlySet<Guid>>.Failure(RunGrantLog.CleanupFailed(_logger, "the host names no operational store, so the answer requests cannot be read", null));
        }

        var gateway = _configuration.Get(PlatformConnection.Name);
        if (gateway.IsFailure || gateway.Value is not { } platform)
        {
            return gateway.ToNewResult<IReadOnlySet<Guid>>();
        }

        var among = FilterOperators.ByName("In");
        var ids = grants.Cast<object?>().ToList();
        var schedules = await platform.Execute<IEnumerable<ScheduleGrantLinkRecord>>(
            Query.From<ScheduleGrantLinkRecord>(PlatformConnection.Name, SchedulePathName, ScheduleContainerName)
                .Where("RunGrantId", among, ids).Where("IsCurrent", true).Where("IsDeleted", false).Build(), cancellationToken).ConfigureAwait(false);
        if (schedules.IsFailure || schedules.Value is null)
        {
            return GenericResult<IReadOnlySet<Guid>>.Failure(RunGrantLog.CleanupFailed(_logger, "the schedules that name a grant could not be read", schedules.CurrentMessage));
        }

        var requests = await _gateways.ByName(DataGatewayNames.HostServices).Execute<IEnumerable<EtlPipelineAnswerRequestRecord>>(
            Query.From<EtlPipelineAnswerRequestRecord>(store, RequestPathName, RequestContainerName).Where("GrantId", among, ids).Build(), cancellationToken).ConfigureAwait(false);
        if (requests.IsFailure || requests.Value is null)
        {
            return GenericResult<IReadOnlySet<Guid>>.Failure(RunGrantLog.CleanupFailed(_logger, "the answer requests that name a grant could not be read", requests.CurrentMessage));
        }

        return GenericResult<IReadOnlySet<Guid>>.Success(schedules.Value.Select(schedule => schedule.RunGrantId)
            .Concat(requests.Value.Where(MayStillUseIt).Select(request => request.GrantId)).OfType<Guid>().ToHashSet());
    }

    // A request that is being kept, may still be answered or is owed its start. A state this host does not know counts as one of these, so its grant stays. A request nobody answered in time is over,
    // whether or not it has been marked so yet.
    private bool MayStillUseIt(EtlPipelineAnswerRequestRecord request)
    {
        var state = AnswerRequestStates.ByName(request.StateName);
        return !state.IsReadable || (state.AcceptsAnAnswer && request.ExpiresAt > _time.GetUtcNow()) || state.OwesTheStart;
    }
}
