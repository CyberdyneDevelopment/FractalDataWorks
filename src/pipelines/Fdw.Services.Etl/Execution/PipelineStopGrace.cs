using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// How long a stopping ETL host lets the pipeline runs in flight go on before it stops them (FDW-3786): the setting
/// <see cref="SettingDefinitions.PipelineStopGraceSeconds"/>, read once as the host starts.
/// </summary>
/// <remarks>
/// Why no default: how long a stop waits for a load decides how much of it is lost, and only a person can say what that costs. A host without
/// the setting does not start, naming it. Why the shutdown timeout is twice the time: the host's shutdown timeout bounds the whole stop, which is the
/// time given to the runs and then the time to close the records of those that were stopped; the service unit's stop timeout must be longer still.
/// The time is read where it can be awaited, in <see cref="StartAsync"/> (FDW-9091), and the same step sets the host's shutdown timeout from it, which the host
/// reads when it stops: the host's options object is the one the host holds, so setting it as the host starts takes effect. The time is used only when the host stops,
/// so nothing reads it before the host has started; one that did would be a defect, and says so.
/// </remarks>
public sealed class PipelineStopGrace : IHostedService
{
    private readonly Func<CancellationToken, Task<IGenericResult<PipelineStopGrace>>>? _read;
    private readonly Action<TimeSpan>? _applied;
    private TimeSpan? _duration;

    private PipelineStopGrace(TimeSpan duration)
    {
        _duration = duration;
    }

    // A time read from the settings as the host starts, and told to the host as its shutdown timeout.
    private PipelineStopGrace(Func<CancellationToken, Task<IGenericResult<PipelineStopGrace>>> read, Action<TimeSpan> applied)
    {
        _read = read;
        _applied = applied;
    }

    /// <summary>Gets how long the runs in flight are given to finish when the host stops.</summary>
    /// <exception cref="InvalidOperationException">The host has not started, so the time has not been read.</exception>
    public TimeSpan Duration => _duration is { } read
        ? read
        : throw new InvalidOperationException("The time a stopping host gives its runs is read as the host starts, and it has not started.");

    /// <summary>Gets how long the host may take to stop altogether: the time given to the runs and as long again to close the records of those stopped.</summary>
    public TimeSpan ShutdownTimeout => Duration + Duration;

    /// <summary>Builds the stated time.</summary>
    /// <param name="duration">The time; positive.</param>
    /// <returns>The time.</returns>
    public static PipelineStopGrace Of(TimeSpan duration)
    {
        return duration > TimeSpan.Zero
            ? new PipelineStopGrace(duration)
            : throw new ArgumentOutOfRangeException(nameof(duration), duration, "The time a stopping host gives its runs is positive.");
    }

    /// <summary>
    /// The 1.8.0 synchronous form of <c>Read</c>, kept in 1.x for a caller with no awaited context (FDW-9091). It blocks a thread on the settings store: it calls the
    /// awaited overload with <see cref="CancellationToken.None"/> and waits for it, so it answers what the awaited form answers. A request, hosted-service or pipeline path
    /// must not call it: await the overload that takes a <see cref="CancellationToken"/> and pass the caller's token. Removed in 2.0 (FDW-9110).
    /// </summary>
#pragma warning disable VSTHRD002 // Why: the 1.8.0 synchronous form, kept for consumers that cannot await; a released public member is not retired in a 1.x release, so it is removed in 2.0 (FDW-9110) and callers await the overload that takes a CancellationToken (FDW-9091).
    public static IGenericResult<PipelineStopGrace> Read(IEffectiveSettingsProvider settings, ILogger logger)
        => Read(settings, logger, CancellationToken.None).GetAwaiter().GetResult();
#pragma warning restore VSTHRD002

    /// <summary>Reads the setting.</summary>
    /// <param name="settings">The effective settings.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <param name="cancellationToken">Cancels the read of the setting.</param>
    /// <returns>The time, or a failure naming the setting when it is not set to a positive number of seconds.</returns>
    public static async Task<IGenericResult<PipelineStopGrace>> Read(IEffectiveSettingsProvider settings, ILogger logger, CancellationToken cancellationToken = default)
    {
        var read = await settings.Read<int>(SettingDefinitions.PipelineStopGraceSeconds, null, null, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure || read.Value is not { } stated)
            return read.ToNewResult<PipelineStopGrace>();

        return !stated.TryGetValue(out var seconds) || seconds <= 0
            ? GenericResult<PipelineStopGrace>.Failure(PipelineRunRecoveryLog.StopGraceSettingMissing(logger, SettingDefinitions.PipelineStopGraceSeconds))
            : GenericResult<PipelineStopGrace>.Success(Of(TimeSpan.FromSeconds(seconds)));
    }

    /// <summary>
    /// Builds the time the host stops with: read once for the host under the system context as the host starts (<see cref="StartAsync"/>), since no request is in
    /// flight then, and set as the host's shutdown timeout.
    /// </summary>
    /// <param name="services">The host's services.</param>
    /// <returns>The time, which has a value once the host has started.</returns>
    public static PipelineStopGrace Create(IServiceProvider services)
    {
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger<PipelineStopGrace>();
        return new PipelineStopGrace(
            async cancellationToken =>
            {
                using var scope = services.CreateScope();
                using var system = new SystemAuthenticationContextScope(scope.ServiceProvider.GetRequiredService<IAuthenticationContextAccessor>());
                return await Read(scope.ServiceProvider.GetRequiredService<IEffectiveSettingsProvider>(), logger, cancellationToken).ConfigureAwait(false);
            },
            shutdownTimeout => services.GetRequiredService<IOptions<HostOptions>>().Value.ShutdownTimeout = shutdownTimeout);
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">The setting is missing or not positive; the host does not start without it.</exception>
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (_read is null)
        {
            return;
        }

        var grace = await _read(cancellationToken).ConfigureAwait(false);
        _duration = grace.IsSuccess && grace.Value is { } stated
            ? stated.Duration
            : throw new InvalidOperationException(string.Concat(grace.CurrentMessage));
        _applied?.Invoke(ShutdownTimeout);
    }

    /// <inheritdoc/>
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
