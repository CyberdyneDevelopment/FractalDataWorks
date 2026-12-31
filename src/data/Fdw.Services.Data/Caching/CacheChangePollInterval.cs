using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Data.Logging;
using Fdw.Services.Settings;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Caching;

/// <summary>
/// Reads how often a host with a result cache looks at the configuration changes the other hosts published (FDW-4782).
/// </summary>
/// <remarks>
/// The number is read for the host, with no tenant. A number the setting
/// <see cref="SettingDefinitions.CacheChangePollIntervalSeconds"/> states wins, and one that is not positive fails and names the
/// setting. When it states none, or the host registers no settings, the interval the host declared at registration applies
/// (<see cref="ConfigurationGatewayTypes.CacheChangePollInterval"/>).
/// </remarks>
public static class CacheChangePollInterval
{
    /// <summary>Reads the interval.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="settings">The settings a stated number is read from, or null when the host registers none.</param>
    /// <param name="declared">The interval the host declared at registration.</param>
    /// <param name="logger">The logger a failure is written to.</param>
    /// <param name="cancellationToken">Cancels the read of the setting.</param>
    /// <returns>The interval, or the failure naming the setting.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<TimeSpan>> Read<TOwner>(IEffectiveSettingsProvider? settings, TimeSpan declared, ILogger<TOwner> logger, CancellationToken cancellationToken = default)
    {
        if (settings is null)
            return Result<TimeSpan>.Succeeded(declared);

        var read = await settings.Read<int>(SettingDefinitions.CacheChangePollIntervalSeconds, null, null, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is not { } stated)
            return read.PassUp<TimeSpan>();

        if (!stated.TryGetValue(out var seconds))
            return Result<TimeSpan>.Succeeded(declared);

        return seconds <= 0
            ? Failure.From(CacheChangeLog<TOwner>.IntervalSettingNotPositive(logger, SettingDefinitions.CacheChangePollIntervalSeconds, seconds))
            : Result<TimeSpan>.Succeeded(TimeSpan.FromSeconds(seconds));
    }
}
