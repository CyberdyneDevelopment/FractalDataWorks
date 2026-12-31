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
    /// <summary>Reads the interval from the platform's settings.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="settings">The settings the number is resolved from.</param>
    /// <param name="logger">The logger a failure is written to.</param>
    /// <param name="cancellationToken">Cancels the read of the setting.</param>
    /// <returns>The interval, or the failure naming the setting.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<TimeSpan>> Read<TOwner>(IEffectiveSettingsProvider settings, ILogger<TOwner> logger, CancellationToken cancellationToken = default)
    {
        var read = await settings.Read<int>(SettingDefinitions.ResetWatchIntervalSeconds, null, null, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is not { } stated)
        {
            return read.PassUp<TimeSpan>();
        }

        return !stated.TryGetValue(out var seconds) || seconds <= 0
            ? Failure.From(DatabaseResetWatcherLog<TOwner>.IntervalSettingMissing(logger, SettingDefinitions.ResetWatchIntervalSeconds))
            : Result<TimeSpan>.Succeeded(TimeSpan.FromSeconds(seconds));
    }
}
