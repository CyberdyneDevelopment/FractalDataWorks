using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Settings;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// Reads how many pipeline runs may be in flight from the platform's settings (FDW-3085).
/// </summary>
/// <remarks>
/// The server limit is read with no tenant: it bounds the host. The tenant limit is read for the run's tenant, so a tenant may
/// override the server's value for itself. A limit that is not set to a positive number refuses the run and names the setting;
/// no limit is assumed.
/// </remarks>
public static class PipelineRunLimits
{
    /// <summary>Reads the two limits for a run of a tenant.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="settings">The settings the limits are resolved from.</param>
    /// <param name="tenantId">The tenant the run belongs to, or <see langword="null"/> for a run that belongs to none.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The limits, or the refusal naming the first setting that is not a positive number.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<PipelineRunLimitValues>> Read<TOwner>(IEffectiveSettingsProvider settings, Guid? tenantId, ILogger<TOwner> logger, CancellationToken cancellationToken = default)
    {
        var server = await Positive(settings, logger, SettingDefinitions.MaxConcurrentPipelineRunsPerServer, null, cancellationToken).ConfigureAwait(false);
        if (!server.HasSucceeded(out var serverValue))
            return server.PassUp<PipelineRunLimitValues>();

        var tenant = await Positive(settings, logger, SettingDefinitions.MaxConcurrentPipelineRunsPerTenant, tenantId, cancellationToken).ConfigureAwait(false);
        return !tenant.HasSucceeded(out var tenantValue)
            ? tenant.PassUp<PipelineRunLimitValues>()
            : Result<PipelineRunLimitValues>.Succeeded(new PipelineRunLimitValues(serverValue, tenantValue));
    }

    // A limit that must be a positive number: one that cannot be read answers the read's own failure (FDW-8119), one nobody states or that is not positive the refusal that names it.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<int>> Positive<TOwner>(IEffectiveSettingsProvider settings, ILogger<TOwner> logger, string settingName, Guid? tenantId, CancellationToken cancellationToken)
    {
        var read = await settings.Read<int>(settingName, tenantId, null, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is not { } stated)
            return read.PassUp<int>();

        return stated.TryGetValue(out var limit) && limit > 0
            ? Result<int>.Succeeded(limit)
            : Failure.From(PipelineRunSchedulerLog<TOwner>.LimitSettingMissing(logger, settingName));
    }
}
