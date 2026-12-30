using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Etl.Logging;
using Fdw.Services.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Execution.Claims;

/// <summary>
/// Holds the four numbers of the durable claim (FDW-6629), read once when the host starts (FDW-9102): the settings are awaited under the system context, and a host that cannot read them, or finds
/// one not usable, does not start, naming the setting.
/// </summary>
/// <remarks>
/// Why a hosted service and not a singleton factory: building a singleton cannot await the read of a setting, and the answer is the same for the host's life. Why it starts before the
/// services that use the numbers: they read <see cref="Settings"/> when they work, after the host has started, and never while the host builds its services. A host that has not started
/// holds none, and asking for them is refused.
/// </remarks>
public sealed class PipelineRunClaimSettingsHolder : IHostedService
{
    private readonly IServiceScopeFactory? _scopes;
    private readonly ILogger<PipelineRunClaimSettingsHolder> _logger;
    private PipelineRunClaimSettings? _settings;

    /// <summary>Initializes a new instance of the <see cref="PipelineRunClaimSettingsHolder"/> class that reads the settings when the host starts.</summary>
    /// <param name="scopes">Makes the scope the settings are read in.</param>
    /// <param name="logger">The logger the refusals are written to.</param>
    public PipelineRunClaimSettingsHolder(IServiceScopeFactory scopes, ILogger<PipelineRunClaimSettingsHolder>? logger = null)
    {
        _scopes = scopes;
        _logger = logger ?? NullLogger<PipelineRunClaimSettingsHolder>.Instance;
    }

    private PipelineRunClaimSettingsHolder(PipelineRunClaimSettings settings)
    {
        _settings = settings;
        _logger = NullLogger<PipelineRunClaimSettingsHolder>.Instance;
    }

    /// <summary>Gets the four numbers.</summary>
    /// <exception cref="InvalidOperationException">The host has not started, so the settings were not read; the message names that.</exception>
    public PipelineRunClaimSettings Settings => Volatile.Read(ref _settings)
        ?? throw new InvalidOperationException(string.Concat(PipelineRunClaimLog<PipelineRunClaimSettingsHolder>.SettingsNotRead(_logger).Message));

    /// <summary>Makes a holder of numbers that are already known, for a caller that reads them itself.</summary>
    /// <param name="settings">The numbers.</param>
    /// <returns>The holder.</returns>
    public static PipelineRunClaimSettingsHolder Of(PipelineRunClaimSettings settings) => new(settings);

    /// <summary>Reads the settings before the host listens.</summary>
    /// <param name="cancellationToken">The host's start token.</param>
    /// <returns>A task that ends when the numbers are held.</returns>
    /// <exception cref="PipelineStartRefusedException">A setting cannot be read or is not usable, or the host registers no settings service; the messages say which.</exception>
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var opened = await Open(cancellationToken).ConfigureAwait(false);
        if (!opened.IsSuccess)
        {
            throw new PipelineStartRefusedException(nameof(PipelineRunClaimSettingsHolder), opened);
        }
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    // Read once: a holder that already has its numbers keeps them and does not read again.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Open(CancellationToken cancellationToken)
    {
        if (Volatile.Read(ref _settings) is not null || _scopes is null)
        {
            return Result.Succeeded();
        }

        var scope = _scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            if (scope.ServiceProvider.GetService<IEffectiveSettingsProvider>() is not { } settings)
            {
                return Failure.From(PipelineRunClaimLog<PipelineRunClaimSettingsHolder>.SettingsNotRegistered(_logger));
            }

            var accessor = scope.ServiceProvider.GetRequiredService<IAuthenticationContextAccessor>();
            if (accessor.Current is null)
            {
                accessor.Current = new SystemAuthenticationContext();
            }

            var read = await PipelineRunClaimSettings.Read(settings, _logger, cancellationToken).ConfigureAwait(false);
            if (!read.HasSucceeded(out var readValue) || readValue is null)
            {
                return read.PassUp();
            }

            Interlocked.CompareExchange(ref _settings, readValue, null);
            return Result.Succeeded();
        }
    }
}
