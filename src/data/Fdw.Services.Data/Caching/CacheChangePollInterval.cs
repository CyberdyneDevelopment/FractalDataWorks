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
    /// <summary>
    /// The 1.8.0 synchronous form of <c>Read</c>, kept in 1.x for a caller with no awaited context (FDW-9091). It blocks a thread on the settings store: it calls the
    /// awaited overload with <see cref="CancellationToken.None"/> and waits for it, so it answers what the awaited form answers. A request, hosted-service or pipeline path
    /// must not call it: await the overload that takes a <see cref="CancellationToken"/> and pass the caller's token. Removed in 2.0 (FDW-9110).
    /// </summary>
#pragma warning disable VSTHRD002 // Why: the 1.8.0 synchronous form, kept for consumers that cannot await; a released public member is not retired in a 1.x release, so it is removed in 2.0 (FDW-9110) and callers await the overload that takes a CancellationToken (FDW-9091).
    public static IGenericResult<TimeSpan> Read(IEffectiveSettingsProvider? settings, TimeSpan declared, ILogger logger)
        => Read(settings, declared, logger, CancellationToken.None).GetAwaiter().GetResult();
#pragma warning restore VSTHRD002

    /// <summary>Reads the interval.</summary>
    /// <param name="settings">The settings a stated number is read from, or null when the host registers none.</param>
    /// <param name="declared">The interval the host declared at registration.</param>
    /// <param name="logger">The logger a failure is written to.</param>
    /// <param name="cancellationToken">Cancels the read of the setting.</param>
    /// <returns>The interval, or the failure naming the setting.</returns>
    public static async Task<IGenericResult<TimeSpan>> Read(IEffectiveSettingsProvider? settings, TimeSpan declared, ILogger logger, CancellationToken cancellationToken = default)
    {
        if (settings is null)
            return GenericResult<TimeSpan>.Success(declared);

        var read = await settings.Read<int>(SettingDefinitions.CacheChangePollIntervalSeconds, null, null, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure || read.Value is not { } stated)
            return read.ToNewResult<TimeSpan>();

        if (!stated.TryGetValue(out var seconds))
            return GenericResult<TimeSpan>.Success(declared);

        return seconds <= 0
            ? GenericResult<TimeSpan>.Failure(CacheChangeLog.IntervalSettingNotPositive(logger, SettingDefinitions.CacheChangePollIntervalSeconds, seconds))
            : GenericResult<TimeSpan>.Success(TimeSpan.FromSeconds(seconds));
    }
}
