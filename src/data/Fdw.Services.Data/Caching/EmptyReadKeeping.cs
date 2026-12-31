using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Logging;
using Fdw.Services.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data.Caching;

/// <summary>
/// Whether this host's configuration gateways keep a read that found nothing (FDW-9956): what the setting
/// <see cref="SettingDefinitions.KeepEmptyConfigurationReads"/> states, else what
/// <see cref="ConfigurationGatewayTypes.KeepEmptyReads"/> declares.
/// </summary>
/// <remarks>
/// The setting is read once, under the system context, as the host starts (<see cref="StartAsync"/>), since it is itself read
/// through the gateway this answers for; reads before that follow the declared value. When the setting turns keeping off, the
/// cache is emptied once, so nothing kept during the start stays.
/// </remarks>
public sealed class EmptyReadKeeping : IHostedService
{
    private readonly Func<CancellationToken, Task<Result<bool>>>? _read;
    private readonly ICacheInvalidator? _invalidator;
    private readonly ILogger<EmptyReadKeeping> _logger;
    private volatile bool _keeps;

    /// <summary>Initializes a new instance of the <see cref="EmptyReadKeeping"/> class.</summary>
    /// <param name="declared">What the host declared at registration.</param>
    /// <param name="read">Reads what applies as the host starts, or null when the host keeps no cache, so nothing is read.</param>
    /// <param name="invalidator">The host's result cache, emptied when keeping is turned off.</param>
    /// <param name="logger">Optional logger.</param>
    public EmptyReadKeeping(
        bool declared,
        Func<CancellationToken, Task<Result<bool>>>? read,
        ICacheInvalidator? invalidator,
        ILogger<EmptyReadKeeping>? logger = null)
    {
        _keeps = declared;
        _read = read;
        _invalidator = invalidator;
        _logger = logger ?? NullLogger<EmptyReadKeeping>.Instance;
    }

    /// <summary>Gets whether a read that found nothing is kept.</summary>
    public bool Keeps => _keeps;

    /// <summary>Builds what the host starts with.</summary>
    /// <param name="services">The host's services.</param>
    /// <returns>The holder; a host with no result cache reads nothing.</returns>
    public static EmptyReadKeeping Create(IServiceProvider services)
    {
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger<EmptyReadKeeping>();
        var invalidator = services.GetService<ICacheInvalidator>();
        if (invalidator is null || services.GetService<MainDataGatewayConfiguration>() is not { EnableCache: true })
            return new EmptyReadKeeping(ConfigurationGatewayTypes.KeepEmptyReads, null, null, logger);

        return new EmptyReadKeeping(
            ConfigurationGatewayTypes.KeepEmptyReads,
            async cancellationToken =>
            {
                using var scope = services.CreateScope();
                using var system = new SystemAuthenticationContextScope(scope.ServiceProvider.GetRequiredService<IAuthenticationContextAccessor>());
                return await Read(services.GetService<IEffectiveSettingsProvider>(), ConfigurationGatewayTypes.KeepEmptyReads, cancellationToken).ConfigureAwait(false);
            },
            invalidator,
            logger);
    }

    /// <summary>Reads whether empty reads are kept.</summary>
    /// <param name="settings">The settings a stated value is read from, or null when the host registers none.</param>
    /// <param name="declared">What the host declared at registration.</param>
    /// <param name="cancellationToken">Cancels the read of the setting.</param>
    /// <returns>The stated value, the declared one when nothing is stated, or the failure of the read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<bool>> Read(IEffectiveSettingsProvider? settings, bool declared, CancellationToken cancellationToken = default)
    {
        if (settings is null)
            return Result<bool>.Succeeded(declared);

        var read = await settings.Read<bool>(SettingDefinitions.KeepEmptyConfigurationReads, null, null, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is not { } stated)
            return read.PassUp<bool>();

        return Result<bool>.Succeeded(stated.TryGetValue(out var keeps) ? keeps : declared);
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">The setting could not be read; the host does not start.</exception>
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (_read is null)
        {
            CacheChangeLog<EmptyReadKeeping>.EmptyReadKeepingNotRead(_logger);
            return;
        }

        var read = await _read(cancellationToken).ConfigureAwait(false);
        _keeps = read.HasSucceeded(out var keeps)
            ? keeps
            : throw new InvalidOperationException(string.Concat(read.CurrentMessage), new UnsuccessfulResultException(read.PassUp()));
        if (!_keeps)
            _invalidator?.InvalidateAll();

        CacheChangeLog<EmptyReadKeeping>.EmptyReadKeepingRead(_logger, _keeps);
    }

    /// <inheritdoc/>
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
