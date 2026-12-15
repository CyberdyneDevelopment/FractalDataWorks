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
    private readonly ILogger _logger;
    private int _announced;

    /// <summary>Initializes a new instance of the <see cref="PipelineEventRelaySwitch"/> class.</summary>
    public PipelineEventRelaySwitch(IEffectiveSettingsProvider settings, ILogger<PipelineEventRelaySwitch>? logger = null)
    {
        _settings = settings;
        _logger = logger ?? NullLogger<PipelineEventRelaySwitch>.Instance;
    }

    /// <summary>
    /// The 1.8.0 synchronous form of <c>IsOn</c>, kept in 1.x for a caller with no awaited context (FDW-9091). It blocks a thread on the settings store: it calls the
    /// awaited overload with <see cref="CancellationToken.None"/> and waits for it, so it answers what the awaited form answers. A request, hosted-service or pipeline path
    /// must not call it: await the overload that takes a <see cref="CancellationToken"/> and pass the caller's token. Removed in 2.0 (FDW-9110).
    /// </summary>
#pragma warning disable VSTHRD002 // Why: the 1.8.0 synchronous form, kept for consumers that cannot await; a released public member is not retired in a 1.x release, so it is removed in 2.0 (FDW-9110) and callers await the overload that takes a CancellationToken (FDW-9091).
    public IGenericResult<bool> IsOn()
        => IsOn(CancellationToken.None).GetAwaiter().GetResult();
#pragma warning restore VSTHRD002

    /// <summary>Tells whether the relay is switched on.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>Whether it is on; or the failure of a read of the setting, which is no answer that the relay is off (FDW-8119).</returns>
    public async Task<IGenericResult<bool>> IsOn(CancellationToken cancellationToken = default)
    {
        var read = await _settings.Read<bool>(SettingDefinitions.PipelineEventRelayEnabled, null, null, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure || read.Value is not { } stated)
        {
            return read.ToNewResult<bool>();
        }

        if (!stated.TryGetValue(out var on))
        {
            Announce(() => PipelineEventRelayLog.RelaySettingMissing(_logger, SettingDefinitions.PipelineEventRelayEnabled));
            return GenericResult<bool>.Success(false);
        }

        if (!on)
        {
            Announce(() => PipelineEventRelayLog.RelayOff(_logger, SettingDefinitions.PipelineEventRelayEnabled));
        }

        return GenericResult<bool>.Success(on);
    }

    private void Announce(System.Action log)
    {
        if (Interlocked.Exchange(ref _announced, 1) == 0)
        {
            log();
        }
    }
}
