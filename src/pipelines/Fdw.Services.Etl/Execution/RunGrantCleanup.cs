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
    private readonly ILogger<RunGrantCleanup> _logger;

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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<int>> Remove(CancellationToken cancellationToken = default)
    {
        IReadOnlyList<EndedRunGrantRecord> ended;
        using (new SystemAuthenticationContextScope(_authentication))
        {
            var kept = await _settings.Read<int>(SettingDefinitions.RunGrantRetentionSeconds, null, null, cancellationToken).ConfigureAwait(false);
            if (!kept.HasSucceeded(out var keptValue) || keptValue is not { } stated)
            {
                return kept.PassUp<int>();
            }

            if (!stated.TryGetValue(out var retention) || retention <= 0)
            {
                RunGrantLog<RunGrantCleanup>.RetentionNotSet(_logger, SettingDefinitions.RunGrantRetentionSeconds);
                return Result<int>.Succeeded(0);
            }

            var read = await Ended(_time.GetUtcNow().AddSeconds(-retention), cancellationToken).ConfigureAwait(false);
            if (!read.HasSucceeded(out var found) || found is null)
            {
                return read.PassUp<int>();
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
                if (!done.HasSucceeded(out var count))
                {
                    return done;
                }

                removed += count;
            }
        }

        RunGrantLog<RunGrantCleanup>.EndedRemoved(_logger, removed, ended.Count);
        return Result<int>.Succeeded(removed);
    }

    // The grants whose time ran out before the oldest one kept, and those revoked before it.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<EndedRunGrantRecord>>> Ended(DateTimeOffset oldest, CancellationToken cancellationToken)
    {
        var gateway = _configuration.Get(PlatformConnection.Name);
        if (!gateway.HasSucceeded(out var platform) || platform is null)
        {
            return gateway.PassUp<IReadOnlyList<EndedRunGrantRecord>>();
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
            if (rows.IsCancelled)
            {
                return rows.PassUp<IReadOnlyList<EndedRunGrantRecord>>();
            }

            if (!rows.HasSucceeded(out var page) || page is null)
            {
                return rows.Caused(RunGrantLog<RunGrantCleanup>.CleanupFailed(_logger, "the ended grants could not be read", rows.CurrentMessage)).PassUp<IReadOnlyList<EndedRunGrantRecord>>();
            }

            found.AddRange(page);
        }

        return Result<IReadOnlyList<EndedRunGrantRecord>>.Succeeded([.. found.DistinctBy(grant => grant.Id)]);
    }

    // Removes those of the grants that nothing names, each with every version of it and all its permissions, in one transaction.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<int>> RemoveUnnamed(IReadOnlyList<Guid> grants, CancellationToken cancellationToken)
    {
        var named = await Named(grants, cancellationToken).ConfigureAwait(false);
        if (!named.HasSucceeded(out var users) || users is null)
        {
            return named.PassUp<int>();
        }

        var unnamed = grants.Where(grant => !users.Contains(grant)).Cast<object?>().ToList();
        if (unnamed.Count == 0)
        {
            return Result<int>.Succeeded(0);
        }

        var gateway = _configuration.Get(PlatformConnection.Name);
        if (!gateway.HasSucceeded(out var platform) || platform is null)
        {
            return gateway.PassUp<int>();
        }

        var begun = await platform.BeginTransaction(PlatformConnection.Name, cancellationToken).ConfigureAwait(false);
        if (!begun.HasSucceeded(out var transaction) || transaction is null)
        {
            return begun.PassUp<int>();
        }

        await using (transaction.ConfigureAwait(false))
        {
            foreach (var (container, field) in new[] { (PermissionContainerName, "GrantId"), (GrantContainerName, "Id") })
            {
                var delete = Delete.From(container).DataStore(PlatformConnection.Name).Path(PathName).Where(field, FilterOperators.ByName("In"), unnamed).Build();
                var deleted = await transaction.Execute<int>(delete.Command, delete.Target, cancellationToken).ConfigureAwait(false);
                if (deleted.IsCancelled)
                {
                    return deleted;
                }

                if (!deleted.IsSuccess)
                {
                    return deleted.Caused(RunGrantLog<RunGrantCleanup>.CleanupFailed(_logger, "the ended grants could not be removed", deleted.CurrentMessage)).PassUp<int>();
                }
            }

            var committed = await transaction.Commit(cancellationToken).ConfigureAwait(false);
            if (committed.IsCancelled)
            {
                return committed.PassUp<int>();
            }

            return committed.IsFailure
                ? committed.Caused(RunGrantLog<RunGrantCleanup>.CleanupFailed(_logger, "the removal of the ended grants could not be committed", committed.CurrentMessage)).PassUp<int>()
                : Result<int>.Succeeded(unnamed.Count);
        }
    }

    // Which of the grants a current schedule names, or an answer request that somebody may still answer or whose start is owed.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlySet<Guid>>> Named(IReadOnlyList<Guid> grants, CancellationToken cancellationToken)
    {
        if (_pipelineRuns.OperationalConnection is not { Length: > 0 } store)
        {
            return Failure.From(RunGrantLog<RunGrantCleanup>.CleanupFailed(_logger, "the host names no operational store, so the answer requests cannot be read", null));
        }

        var gateway = _configuration.Get(PlatformConnection.Name);
        if (!gateway.HasSucceeded(out var platform) || platform is null)
        {
            return gateway.PassUp<IReadOnlySet<Guid>>();
        }

        var among = FilterOperators.ByName("In");
        var ids = grants.Cast<object?>().ToList();
        var schedules = await platform.Execute<IEnumerable<ScheduleGrantLinkRecord>>(
            Query.From<ScheduleGrantLinkRecord>(PlatformConnection.Name, SchedulePathName, ScheduleContainerName)
                .Where("RunGrantId", among, ids).Where("IsCurrent", true).Where("IsDeleted", false).Build(), cancellationToken).ConfigureAwait(false);
        if (schedules.IsCancelled)
        {
            return schedules.PassUp<IReadOnlySet<Guid>>();
        }

        if (!schedules.HasSucceeded(out var scheduled) || scheduled is null)
        {
            return schedules.Caused(RunGrantLog<RunGrantCleanup>.CleanupFailed(_logger, "the schedules that name a grant could not be read", schedules.CurrentMessage)).PassUp<IReadOnlySet<Guid>>();
        }

        var requests = await _gateways.ByName(DataGatewayNames.HostServices).Execute<IEnumerable<EtlPipelineAnswerRequestRecord>>(
            Query.From<EtlPipelineAnswerRequestRecord>(store, RequestPathName, RequestContainerName).Where("GrantId", among, ids).Build(), cancellationToken).ConfigureAwait(false);
        if (requests.IsCancelled)
        {
            return requests.PassUp<IReadOnlySet<Guid>>();
        }

        if (!requests.HasSucceeded(out var requested) || requested is null)
        {
            return requests.Caused(RunGrantLog<RunGrantCleanup>.CleanupFailed(_logger, "the answer requests that name a grant could not be read", requests.CurrentMessage)).PassUp<IReadOnlySet<Guid>>();
        }

        return Result<IReadOnlySet<Guid>>.Succeeded(scheduled.Select(schedule => schedule.RunGrantId)
            .Concat(requested.Where(MayStillUseIt).Select(request => request.GrantId)).OfType<Guid>().ToHashSet());
    }

    // A request that is being kept, may still be answered or is owed its start. A state this host does not know counts as one of these, so its grant stays. A request nobody answered in time is over,
    // whether or not it has been marked so yet.
    private bool MayStillUseIt(EtlPipelineAnswerRequestRecord request)
    {
        var state = AnswerRequestStates.ByName(request.StateName);
        return !state.IsReadable || (state.AcceptsAnAnswer && request.ExpiresAt > _time.GetUtcNow()) || state.OwesTheStart;
    }
}
