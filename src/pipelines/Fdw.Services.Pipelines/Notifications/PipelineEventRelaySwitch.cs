using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Pipelines.Logging;
using Fdw.Services.Settings;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Pipelines.Notifications;

/// <summary>
/// Whether a host that serves no hub relays its pipeline events (FDW-3773): the
/// <see cref="SettingDefinitions.PipelineEventRelayEnabled"/> setting, read through the effective settings
/// provider each time an event is sent. Off, or no value, publishes nothing; either is said once, not once per event.
/// </summary>
public sealed class PipelineEventRelaySwitch
{
    private readonly IEffectiveSettingsProvider _settings;
    private readonly ILogger<PipelineEventRelaySwitch> _logger;
    private int _announced;

    /// <summary>Initializes a new instance of the <see cref="PipelineEventRelaySwitch"/> class.</summary>
    public PipelineEventRelaySwitch(IEffectiveSettingsProvider settings, ILogger<PipelineEventRelaySwitch>? logger = null)
    {
        _settings = settings;
        _logger = logger ?? NullLogger<PipelineEventRelaySwitch>.Instance;
    }

    /// <summary>Tells whether the relay is switched on.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>Whether it is on; or the failure of a read of the setting, which is no answer that the relay is off (FDW-8119).</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<bool>> IsOn(CancellationToken cancellationToken = default)
    {
        var read = await _settings.Read<bool>(SettingDefinitions.PipelineEventRelayEnabled, null, null, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is not { } stated)
        {
            return read.PassUp<bool>();
        }

        if (!stated.TryGetValue(out var on))
        {
            Announce(() => PipelineEventRelayLog<PipelineEventRelaySwitch>.RelaySettingMissing(_logger, SettingDefinitions.PipelineEventRelayEnabled));
            return Result<bool>.Succeeded(false);
        }

        if (!on)
        {
            Announce(() => PipelineEventRelayLog<PipelineEventRelaySwitch>.RelayOff(_logger, SettingDefinitions.PipelineEventRelayEnabled));
        }

        return Result<bool>.Succeeded(on);
    }

    private void Announce(System.Action log)
    {
        if (Interlocked.Exchange(ref _announced, 1) == 0)
        {
            log();
        }
    }
}
