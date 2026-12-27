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
    /// <summary>
    /// The 1.8.0 synchronous form of <c>Read</c>, kept in 1.x for a caller with no awaited context (FDW-9091). It blocks a thread on the settings store: it calls the
    /// awaited overload with <see cref="CancellationToken.None"/> and waits for it, so it answers what the awaited form answers. A request, hosted-service or pipeline path
    /// must not call it: await the overload that takes a <see cref="CancellationToken"/> and pass the caller's token. Removed in 2.0 (FDW-9110).
    /// </summary>
#pragma warning disable VSTHRD002 // Why: the 1.8.0 synchronous form, kept for consumers that cannot await; a released public member is not retired in a 1.x release, so it is removed in 2.0 (FDW-9110) and callers await the overload that takes a CancellationToken (FDW-9091).
    public static IGenericResult<int> Read(IEffectiveSettingsProvider settings, ILogger logger)
        => Read(settings, logger, CancellationToken.None).GetAwaiter().GetResult();
#pragma warning restore VSTHRD002

    /// <summary>Reads the limit.</summary>
    /// <param name="settings">The settings, read for the host.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The number of times, zero or more; a failure naming the setting when it is not set or is negative.</returns>
    public static async Task<IGenericResult<int>> Read(IEffectiveSettingsProvider settings, ILogger logger, CancellationToken cancellationToken = default)
    {
        var read = await ReadStated(settings, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure || read.Value is not { } stated)
            return read.ToNewResult<int>();

        return stated.TryGetValue(out var limit)
            ? GenericResult<int>.Success(limit)
            : GenericResult<int>.Failure(PipelineRunRecoveryLog.RestartLimitMissing(logger, SettingDefinitions.MaxPipelineRunRestarts));
    }

    /// <summary>Reads the limit, with a setting that is not set apart from a failed read (FDW-10818).</summary>
    /// <param name="settings">The settings, read for the host.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The limit; nothing stated when the setting is not set or is negative; the failure of the read.</returns>
    internal static async Task<IGenericResult<StatedSetting<int>>> ReadStated(IEffectiveSettingsProvider settings, CancellationToken cancellationToken = default)
    {
        var read = await settings.Read<int>(SettingDefinitions.MaxPipelineRunRestarts, null, null, cancellationToken).ConfigureAwait(false);
        return read.IsSuccess && read.Value is { } stated && stated.TryGetValue(out var limit) && limit < 0
            ? GenericResult<StatedSetting<int>>.Success(StatedSetting<int>.Nothing)
            : read;
    }
}
