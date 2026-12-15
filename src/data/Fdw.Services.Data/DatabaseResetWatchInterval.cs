using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Data.Logging;
using Fdw.Services.Settings;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data;

/// <summary>
/// Reads how often a host looks at its configuration databases to see whether one was reset (FDW-3207).
/// </summary>
/// <remarks>
/// The number is read for the host, with no tenant. A number that is not set to a positive value fails and names the setting; no number
/// is assumed.
/// </remarks>
public static class DatabaseResetWatchInterval
{
    /// <summary>
    /// The 1.8.0 synchronous form of <c>Read</c>, kept in 1.x for a caller with no awaited context (FDW-9091). It blocks a thread on the settings store: it calls the
    /// awaited overload with <see cref="CancellationToken.None"/> and waits for it, so it answers what the awaited form answers. A request, hosted-service or pipeline path
    /// must not call it: await the overload that takes a <see cref="CancellationToken"/> and pass the caller's token. Removed in 2.0 (FDW-9110).
    /// </summary>
#pragma warning disable VSTHRD002 // Why: the 1.8.0 synchronous form, kept for consumers that cannot await; a released public member is not retired in a 1.x release, so it is removed in 2.0 (FDW-9110) and callers await the overload that takes a CancellationToken (FDW-9091).
    public static IGenericResult<TimeSpan> Read(IEffectiveSettingsProvider settings, ILogger logger)
        => Read(settings, logger, CancellationToken.None).GetAwaiter().GetResult();
#pragma warning restore VSTHRD002

    /// <summary>Reads the interval from the platform's settings.</summary>
    /// <param name="settings">The settings the number is resolved from.</param>
    /// <param name="logger">The logger a failure is written to.</param>
    /// <param name="cancellationToken">Cancels the read of the setting.</param>
    /// <returns>The interval, or the failure naming the setting.</returns>
    public static async Task<IGenericResult<TimeSpan>> Read(IEffectiveSettingsProvider settings, ILogger logger, CancellationToken cancellationToken = default)
    {
        var read = await settings.Read<int>(SettingDefinitions.ResetWatchIntervalSeconds, null, null, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure || read.Value is not { } stated)
        {
            return read.ToNewResult<TimeSpan>();
        }

        return !stated.TryGetValue(out var seconds) || seconds <= 0
            ? GenericResult<TimeSpan>.Failure(DatabaseResetWatcherLog.IntervalSettingMissing(logger, SettingDefinitions.ResetWatchIntervalSeconds))
            : GenericResult<TimeSpan>.Success(TimeSpan.FromSeconds(seconds));
    }
}
