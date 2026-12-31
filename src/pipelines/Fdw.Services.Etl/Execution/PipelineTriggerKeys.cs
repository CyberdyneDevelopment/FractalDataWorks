using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Extensions;
using Fdw.Data;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Services.Pipelines;
using Fdw.Services.Hosts.Abstractions;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// Keeps the key of every scheduled fire the host has taken in etl.PipelineTriggerKey (FDW-4317). A key is claimed before the run is made and bound to the run once it exists, so a retry
/// of the fire finds the run and gets it back. How long a key is remembered is the setting <see cref="SettingDefinitions.PipelineTriggerKeyRetentionSeconds"/>; keys past it are removed as
/// the next fire claims one, so nothing else removes them.
/// </summary>
public sealed class PipelineTriggerKeys : IPipelineTriggerKeys
{
    private const string PathName = "etl";
    private const string ContainerName = "PipelineTriggerKey";

    private readonly IServiceScopeFactory _scopes;
    private readonly TimeProvider _time;
    private readonly IHostPipelineRuns _pipelineRuns;
    private readonly ILogger<PipelineTriggerKeys> _logger;

    /// <summary>Initializes a new instance of the <see cref="PipelineTriggerKeys"/> class.</summary>
    /// <param name="scopes">Makes the scope each call works in, since the data gateways are scoped.</param>
    /// <param name="time">The clock the retention is measured by.</param>
    /// <param name="pipelineRuns">The host's pipeline runs, which name the operational store.</param>
    /// <param name="logger">The logger.</param>
    public PipelineTriggerKeys(IServiceScopeFactory scopes, TimeProvider time, IHostPipelineRuns pipelineRuns, ILogger<PipelineTriggerKeys>? logger = null)
    {
        _scopes = scopes;
        _time = time;
        _pipelineRuns = pipelineRuns;
        _logger = logger ?? NullLogger<PipelineTriggerKeys>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<PipelineTriggerKeyClaim>> Claim(Guid tenantId, string key, DateTimeOffset fireTime, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(key))
            return Failure.From(PipelineTriggerKeyLog<PipelineTriggerKeys>.TriggerKeyRequired(_logger, "claim"));

        var scope = _scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            Elevate(scope.ServiceProvider, tenantId);
            var open = Open(scope.ServiceProvider);
            if (!open.HasSucceeded(out var openValue))
            {
                return open.PassUp<PipelineTriggerKeyClaim>();
            }

            var kept = await scope.ServiceProvider.GetRequiredService<IEffectiveSettingsProvider>()
                .Read<int>(SettingDefinitions.PipelineTriggerKeyRetentionSeconds, null, null, cancellationToken).ConfigureAwait(false);
            if (!kept.HasSucceeded(out var keptValue) || keptValue is not { } keptStated)
            {
                return kept.PassUp<PipelineTriggerKeyClaim>();
            }

            if (!keptStated.TryGetValue(out var retention) || retention <= 0)
            {
                return Failure.From(PipelineTriggerKeyLog<PipelineTriggerKeys>.RetentionNotSet(_logger, SettingDefinitions.PipelineTriggerKeyRetentionSeconds));
            }

            var oldest = _time.GetUtcNow().AddSeconds(-retention);
            if (fireTime < oldest)
            {
                return Failure.From(PipelineTriggerKeyLog<PipelineTriggerKeys>.KeyExpired(_logger, key, fireTime, retention, SettingDefinitions.PipelineTriggerKeyRetentionSeconds));
            }

            var (gateway, store) = openValue;

            // Keys past the retention are removed as the next fire claims one: the fire time is what ages a key.
            var swept = await gateway.Execute<int>(
                Delete.From(ContainerName).DataStore(store).Path(PathName).Where("FireTime", FilterOperators.ByName("LessThan"), oldest).Build(), cancellationToken).ConfigureAwait(false);
            if (swept.IsCancelled)
            {
                return swept.PassUp<PipelineTriggerKeyClaim>();
            }

            if (swept.IsFailure)
            {
                return swept.Caused(PipelineTriggerKeyLog<PipelineTriggerKeys>.KeyNotKept(_logger, key, swept.CurrentMessage)).PassUp<PipelineTriggerKeyClaim>();
            }

            return await ClaimRow(gateway, store, tenantId, key, fireTime, cancellationToken).ConfigureAwait(false);
        }
    }

    // The key's row: claimed by this fire, or, when the insert is refused, the earlier fire's run that holds it; a cancel is passed up whole.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<PipelineTriggerKeyClaim>> ClaimRow(
        IDataGateway gateway, string store, Guid tenantId, string key, DateTimeOffset fireTime, CancellationToken cancellationToken)
    {
        var inserted = await gateway.Execute<int>(
            Insert.Into<EtlPipelineTriggerKeyRecord>(ContainerName).DataStore(store).Path(PathName)
                .Value(new EtlPipelineTriggerKeyRecord { TenantId = tenantId, KeyText = key, FireTime = fireTime }),
            cancellationToken).ConfigureAwait(false);
        if (inserted.IsCancelled)
        {
            return inserted.PassUp<PipelineTriggerKeyClaim>();
        }

        if (inserted.HasSucceeded(out _))
        {
            return Result<PipelineTriggerKeyClaim>.Succeeded(PipelineTriggerKeyClaim.Claimed);
        }

        // The insert was refused: most likely the unique key (tenant, key) is taken by an earlier call. Read it; a key that is not there means the insert failed for another reason.
        var held = await gateway.Execute<System.Collections.Generic.IEnumerable<EtlPipelineTriggerKeyRecord>>(
            Query.From<EtlPipelineTriggerKeyRecord>(store, PathName, ContainerName).Where("TenantId", tenantId).Where("KeyText", key).Build(), cancellationToken).ConfigureAwait(false);
        if (held.IsCancelled)
        {
            return held.PassUp<PipelineTriggerKeyClaim>();
        }

        if (!held.HasSucceeded(out var heldValue) || heldValue is null)
        {
            return held.Caused(PipelineTriggerKeyLog<PipelineTriggerKeys>.KeyNotKept(_logger, key, held.CurrentMessage)).PassUp<PipelineTriggerKeyClaim>();
        }

        var earlier = heldValue.FirstOrDefault();
        if (earlier is null)
        {
            return Failure.From(PipelineTriggerKeyLog<PipelineTriggerKeys>.KeyNotKept(_logger, key, inserted.CurrentMessage));
        }

        return earlier.ExecutionId is { } executionId
            ? Result<PipelineTriggerKeyClaim>.Succeeded(PipelineTriggerKeyClaim.Existing(executionId))
            : Failure.From(PipelineTriggerKeyLog<PipelineTriggerKeys>.KeyInProgress(_logger, key));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Bind(Guid tenantId, string key, Guid executionId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(key))
            return Failure.From(PipelineTriggerKeyLog<PipelineTriggerKeys>.TriggerKeyRequired(_logger, "bind"));

        var scope = _scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            Elevate(scope.ServiceProvider, tenantId);
            var open = Open(scope.ServiceProvider);
            if (!open.HasSucceeded(out var openValue))
            {
                return open.PassUp();
            }

            var bound = await openValue.Gateway.Execute<int>(
                Update.In<EtlPipelineTriggerKeyBind>(ContainerName).DataStore(openValue.Store).Path(PathName)
                    .Where("TenantId", tenantId).Where("KeyText", key)
                    .Value(new EtlPipelineTriggerKeyBind { ExecutionId = executionId }),
                cancellationToken).ConfigureAwait(false);
            if (bound.IsCancelled)
            {
                return bound.WithoutValue();
            }

            if (!bound.HasSucceeded(out var boundValue))
            {
                return bound.Caused(PipelineTriggerKeyLog<PipelineTriggerKeys>.KeyNotBound(_logger, key, executionId, bound.CurrentMessage)).PassUp();
            }

            return boundValue > 0
                ? Result.Succeeded()
                : Failure.From(PipelineTriggerKeyLog<PipelineTriggerKeys>.KeyNotBound(_logger, key, executionId, "the key has no row"));
        }
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Release(Guid tenantId, string key, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(key))
            return Failure.From(PipelineTriggerKeyLog<PipelineTriggerKeys>.TriggerKeyRequired(_logger, "release"));

        var scope = _scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            Elevate(scope.ServiceProvider, tenantId);
            var open = Open(scope.ServiceProvider);
            if (!open.HasSucceeded(out var openValue))
            {
                return open.PassUp();
            }

            var released = await openValue.Gateway.Execute<int>(
                Delete.From(ContainerName).DataStore(openValue.Store).Path(PathName).Where("TenantId", tenantId).Where("KeyText", key).Build(), cancellationToken).ConfigureAwait(false);
            if (released.IsCancelled)
            {
                return released.WithoutValue();
            }

            return released.HasSucceeded(out _)
                ? Result.Succeeded()
                : released.Caused(PipelineTriggerKeyLog<PipelineTriggerKeys>.KeyNotBound(_logger, key, Guid.Empty, released.CurrentMessage)).PassUp();
        }
    }

    [ReturnsResultCodes(60331)]
    private Result<(IDataGateway Gateway, string Store)> Open(IServiceProvider services)
    {
        var store = _pipelineRuns.OperationalConnection;
        return string.IsNullOrWhiteSpace(store)
            ? Failure.From(PipelineTriggerKeyLog<PipelineTriggerKeys>.StoreNotNamed(_logger))
            : Result<(IDataGateway Gateway, string Store)>.Succeeded((services.GetRequiredService<IDataGatewayProvider>().ByName(DataGatewayNames.HostServices), store));
    }

    // The bookkeeping context of the key: its tenant rides on it so the row lands under the fire's tenant.
    private static void Elevate(IServiceProvider services, Guid tenantId)
    {
        // Why required (FDW-4395): every host that runs the pipeline types registers the accessor, so an absent one is a host that is built wrong, and
        // the bookkeeping row would be written under no tenant context. It is a missing registration to be seen, not a case to step over.
        var accessor = services.GetRequiredService<IAuthenticationContextAccessor>();
        if (accessor.Current is not null)
        {
            return;
        }

        accessor.Current = new SystemAuthenticationContext(tenantId);
    }
}
