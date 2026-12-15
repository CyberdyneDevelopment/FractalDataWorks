using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Etl.Logging;
using Fdw.Services.Settings;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Execution.Claims;

/// <summary>
/// The four numbers of the durable claim (FDW-6629), each a setting with no default in code: how long a claim is leased, how often its holder renews it, how often a waiting run asks again and
/// how long a call waits for the claim lock.
/// </summary>
/// <param name="LeaseSeconds">The lease the claim procedures give a row, in seconds.</param>
/// <param name="RenewalSeconds">How often the holder renews, in seconds; less than the lease.</param>
/// <param name="WaitingPollSeconds">How often a waiting run asks again, in seconds.</param>
/// <param name="LockTimeoutMilliseconds">How long a procedure call waits for the claim lock, in milliseconds.</param>
public sealed record PipelineRunClaimSettings(int LeaseSeconds, int RenewalSeconds, int WaitingPollSeconds, int LockTimeoutMilliseconds)
{
    /// <summary>
    /// The 1.8.0 synchronous form of <c>Read</c>, kept in 1.x for a caller with no awaited context (FDW-9091). It blocks a thread on the settings store: it calls the
    /// awaited overload with <see cref="CancellationToken.None"/> and waits for it, so it answers what the awaited form answers. A request, hosted-service or pipeline path
    /// must not call it: await the overload that takes a <see cref="CancellationToken"/> and pass the caller's token. Removed in 2.0 (FDW-9110).
    /// </summary>
#pragma warning disable VSTHRD002 // Why: the 1.8.0 synchronous form, kept for consumers that cannot await; a released public member is not retired in a 1.x release, so it is removed in 2.0 (FDW-9110) and callers await the overload that takes a CancellationToken (FDW-9091).
    public static IGenericResult<PipelineRunClaimSettings> Read(IEffectiveSettingsProvider settings, ILogger logger)
        => Read(settings, logger, CancellationToken.None).GetAwaiter().GetResult();
#pragma warning restore VSTHRD002

    /// <summary>Reads the four settings.</summary>
    /// <param name="settings">The effective settings.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The settings, or a failure naming the first that is not set or not usable.</returns>
    public static async Task<IGenericResult<PipelineRunClaimSettings>> Read(IEffectiveSettingsProvider settings, ILogger logger, CancellationToken cancellationToken = default)
    {
        var lease = await Number(settings, logger, SettingDefinitions.PipelineRunClaimLeaseSeconds, "it is not set to a positive number of seconds", cancellationToken).ConfigureAwait(false);
        if (lease.IsFailure)
            return lease.ToNewResult<PipelineRunClaimSettings>();
        if (lease.Value < 1)
            return Refused(logger, SettingDefinitions.PipelineRunClaimLeaseSeconds, "it is not set to a positive number of seconds");

        var renewal = await Number(settings, logger, SettingDefinitions.PipelineRunClaimRenewalSeconds, "it is not set to a positive number of seconds less than the lease", cancellationToken).ConfigureAwait(false);
        if (renewal.IsFailure)
            return renewal.ToNewResult<PipelineRunClaimSettings>();
        if (renewal.Value < 1 || renewal.Value >= lease.Value)
            return Refused(logger, SettingDefinitions.PipelineRunClaimRenewalSeconds, "it is not set to a positive number of seconds less than the lease");

        var poll = await Number(settings, logger, SettingDefinitions.PipelineRunClaimWaitingPollSeconds, "it is not set to a positive number of seconds", cancellationToken).ConfigureAwait(false);
        if (poll.IsFailure)
            return poll.ToNewResult<PipelineRunClaimSettings>();
        if (poll.Value < 1)
            return Refused(logger, SettingDefinitions.PipelineRunClaimWaitingPollSeconds, "it is not set to a positive number of seconds");

        var lockTimeout = await Number(settings, logger, SettingDefinitions.PipelineRunClaimLockTimeoutMilliseconds, "it is not set to a number of milliseconds of 0 or more", cancellationToken).ConfigureAwait(false);
        if (lockTimeout.IsFailure)
            return lockTimeout.ToNewResult<PipelineRunClaimSettings>();
        if (lockTimeout.Value < 0)
            return Refused(logger, SettingDefinitions.PipelineRunClaimLockTimeoutMilliseconds, "it is not set to a number of milliseconds of 0 or more");

        return GenericResult<PipelineRunClaimSettings>.Success(new PipelineRunClaimSettings(lease.Value, renewal.Value, poll.Value, lockTimeout.Value));
    }

    // The number a setting states: the read's own failure when it cannot be read (FDW-8119), and the refusal that says why when nobody states one. No number stands in for a
    // setting nobody states, a lock timeout of 0 included.
    private static async Task<IGenericResult<int>> Number(IEffectiveSettingsProvider settings, ILogger logger, string settingName, string reason, CancellationToken cancellationToken)
    {
        var read = await settings.Read<int>(settingName, null, null, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure || read.Value is not { } stated)
            return read.ToNewResult<int>();

        return stated.TryGetValue(out var number)
            ? GenericResult<int>.Success(number)
            : GenericResult<int>.Failure(PipelineRunClaimLog.SettingNotUsable(logger, settingName, reason));
    }

    private static IGenericResult<PipelineRunClaimSettings> Refused(ILogger logger, string setting, string reason)
        => GenericResult<PipelineRunClaimSettings>.Failure(PipelineRunClaimLog.SettingNotUsable(logger, setting, reason));
}
