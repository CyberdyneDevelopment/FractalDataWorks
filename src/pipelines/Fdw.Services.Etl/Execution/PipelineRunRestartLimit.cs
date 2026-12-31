using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Settings;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// Reads how many times the host starts the same pipeline run again after the host stopped while it ran (FDW-3236). The number is the setting
/// <see cref="SettingDefinitions.MaxPipelineRunRestarts"/>; there is no default in code, so a setting that is not set, or is negative, is a failure.
/// </summary>
public static class PipelineRunRestartLimit
{
    /// <summary>Reads the limit.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="settings">The settings, read for the host.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The number of times, zero or more; a failure naming the setting when it is not set or is negative.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<int>> Read<TOwner>(IEffectiveSettingsProvider settings, ILogger<TOwner> logger, CancellationToken cancellationToken = default)
    {
        var read = await ReadStated(settings, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is not { } stated)
            return read.PassUp<int>();

        return stated.TryGetValue(out var limit)
            ? Result<int>.Succeeded(limit)
            : Failure.From(PipelineRunRecoveryLog<TOwner>.RestartLimitMissing(logger, SettingDefinitions.MaxPipelineRunRestarts));
    }

    /// <summary>Reads the limit, with a setting that is not set apart from a failed read (FDW-10818).</summary>
    /// <param name="settings">The settings, read for the host.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The limit; nothing stated when the setting is not set or is negative; the failure of the read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result<StatedSetting<int>>> ReadStated(IEffectiveSettingsProvider settings, CancellationToken cancellationToken = default)
    {
        var read = await settings.Read<int>(SettingDefinitions.MaxPipelineRunRestarts, null, null, cancellationToken).ConfigureAwait(false);
        return read.HasSucceeded(out var stated) && stated is not null && stated.TryGetValue(out var limit) && limit < 0
            ? Result<StatedSetting<int>>.Succeeded(StatedSetting<int>.Nothing)
            : read;
    }
}
