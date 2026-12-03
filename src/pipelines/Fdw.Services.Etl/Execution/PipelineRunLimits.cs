using System;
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
    /// <param name="settings">The settings the limits are resolved from.</param>
    /// <param name="tenantId">The tenant the run belongs to, or <see langword="null"/> for a run that belongs to none.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>The limits, or the refusal naming the first setting that is not a positive number.</returns>
    public static IGenericResult<PipelineRunLimitValues> Read(IEffectiveSettingsProvider settings, Guid? tenantId, ILogger logger)
    {
        var server = Positive(settings, logger, SettingDefinitions.MaxConcurrentPipelineRunsPerServer, null);
        if (server.IsFailure)
            return server.ToNewResult<PipelineRunLimitValues>();

        var tenant = Positive(settings, logger, SettingDefinitions.MaxConcurrentPipelineRunsPerTenant, tenantId);
        return tenant.IsFailure
            ? tenant.ToNewResult<PipelineRunLimitValues>()
            : GenericResult<PipelineRunLimitValues>.Success(new PipelineRunLimitValues(server.Value, tenant.Value));
    }

    // A limit that must be a positive number: one that cannot be read answers the read's own failure (FDW-8119), one nobody states or that is not positive the refusal that names it.
    private static IGenericResult<int> Positive(IEffectiveSettingsProvider settings, ILogger logger, string settingName, Guid? tenantId)
    {
        var read = settings.Read<int>(settingName, tenantId);
        if (read.IsFailure || read.Value is not { } stated)
            return read.ToNewResult<int>();

        return stated.TryGetValue(out var limit) && limit > 0
            ? GenericResult<int>.Success(limit)
            : GenericResult<int>.Failure(PipelineRunSchedulerLog.LimitSettingMissing(logger, settingName));
    }
}
