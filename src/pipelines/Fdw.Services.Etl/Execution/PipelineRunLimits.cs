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
    /// <summary>
    /// The 1.8.0 synchronous form of <c>Read</c>, kept in 1.x for a caller with no awaited context (FDW-9091). It blocks a thread on the settings store: it calls the
    /// awaited overload with <see cref="CancellationToken.None"/> and waits for it, so it answers what the awaited form answers. A request, hosted-service or pipeline path
    /// must not call it: await the overload that takes a <see cref="CancellationToken"/> and pass the caller's token. Removed in 2.0 (FDW-9110).
    /// </summary>
#pragma warning disable VSTHRD002 // Why: the 1.8.0 synchronous form, kept for consumers that cannot await; a released public member is not retired in a 1.x release, so it is removed in 2.0 (FDW-9110) and callers await the overload that takes a CancellationToken (FDW-9091).
    public static IGenericResult<PipelineRunLimitValues> Read(IEffectiveSettingsProvider settings, Guid? tenantId, ILogger logger)
        => Read(settings, tenantId, logger, CancellationToken.None).GetAwaiter().GetResult();
#pragma warning restore VSTHRD002

    /// <summary>Reads the two limits for a run of a tenant.</summary>
    /// <param name="settings">The settings the limits are resolved from.</param>
    /// <param name="tenantId">The tenant the run belongs to, or <see langword="null"/> for a run that belongs to none.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The limits, or the refusal naming the first setting that is not a positive number.</returns>
    public static async Task<IGenericResult<PipelineRunLimitValues>> Read(IEffectiveSettingsProvider settings, Guid? tenantId, ILogger logger, CancellationToken cancellationToken = default)
    {
        var server = await Positive(settings, logger, SettingDefinitions.MaxConcurrentPipelineRunsPerServer, null, cancellationToken).ConfigureAwait(false);
        if (server.IsFailure)
            return server.ToNewResult<PipelineRunLimitValues>();

        var tenant = await Positive(settings, logger, SettingDefinitions.MaxConcurrentPipelineRunsPerTenant, tenantId, cancellationToken).ConfigureAwait(false);
        return tenant.IsFailure
            ? tenant.ToNewResult<PipelineRunLimitValues>()
            : GenericResult<PipelineRunLimitValues>.Success(new PipelineRunLimitValues(server.Value, tenant.Value));
    }

    // A limit that must be a positive number: one that cannot be read answers the read's own failure (FDW-8119), one nobody states or that is not positive the refusal that names it.
    private static async Task<IGenericResult<int>> Positive(IEffectiveSettingsProvider settings, ILogger logger, string settingName, Guid? tenantId, CancellationToken cancellationToken)
    {
        var read = await settings.Read<int>(settingName, tenantId, null, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure || read.Value is not { } stated)
            return read.ToNewResult<int>();

        return stated.TryGetValue(out var limit) && limit > 0
            ? GenericResult<int>.Success(limit)
            : GenericResult<int>.Failure(PipelineRunSchedulerLog.LimitSettingMissing(logger, settingName));
    }
}
