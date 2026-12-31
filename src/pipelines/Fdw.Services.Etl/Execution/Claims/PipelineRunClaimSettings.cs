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
    /// <summary>Reads the four settings.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="settings">The effective settings.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The settings, or a failure naming the first that is not set or not usable.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<PipelineRunClaimSettings>> Read<TOwner>(IEffectiveSettingsProvider settings, ILogger<TOwner> logger, CancellationToken cancellationToken = default)
    {
        var lease = await Number(settings, logger, SettingDefinitions.PipelineRunClaimLeaseSeconds, "it is not set to a positive number of seconds", cancellationToken).ConfigureAwait(false);
        if (!lease.HasSucceeded(out var leaseValue))
            return lease.PassUp<PipelineRunClaimSettings>();
        if (leaseValue < 1)
            return Refused(logger, SettingDefinitions.PipelineRunClaimLeaseSeconds, "it is not set to a positive number of seconds");

        var renewal = await Number(settings, logger, SettingDefinitions.PipelineRunClaimRenewalSeconds, "it is not set to a positive number of seconds less than the lease", cancellationToken).ConfigureAwait(false);
        if (!renewal.HasSucceeded(out var renewalValue))
            return renewal.PassUp<PipelineRunClaimSettings>();
        if (renewalValue < 1 || renewalValue >= leaseValue)
            return Refused(logger, SettingDefinitions.PipelineRunClaimRenewalSeconds, "it is not set to a positive number of seconds less than the lease");

        var poll = await Number(settings, logger, SettingDefinitions.PipelineRunClaimWaitingPollSeconds, "it is not set to a positive number of seconds", cancellationToken).ConfigureAwait(false);
        if (!poll.HasSucceeded(out var pollValue))
            return poll.PassUp<PipelineRunClaimSettings>();
        if (pollValue < 1)
            return Refused(logger, SettingDefinitions.PipelineRunClaimWaitingPollSeconds, "it is not set to a positive number of seconds");

        var lockTimeout = await Number(settings, logger, SettingDefinitions.PipelineRunClaimLockTimeoutMilliseconds, "it is not set to a number of milliseconds of 0 or more", cancellationToken).ConfigureAwait(false);
        if (!lockTimeout.HasSucceeded(out var lockTimeoutValue))
            return lockTimeout.PassUp<PipelineRunClaimSettings>();
        if (lockTimeoutValue < 0)
            return Refused(logger, SettingDefinitions.PipelineRunClaimLockTimeoutMilliseconds, "it is not set to a number of milliseconds of 0 or more");

        return Result<PipelineRunClaimSettings>.Succeeded(new PipelineRunClaimSettings(leaseValue, renewalValue, pollValue, lockTimeoutValue));
    }

    // The number a setting states: the read's own failure when it cannot be read (FDW-8119), and the refusal that says why when nobody states one. No number stands in for a
    // setting nobody states, a lock timeout of 0 included.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<int>> Number<TOwner>(IEffectiveSettingsProvider settings, ILogger<TOwner> logger, string settingName, string reason, CancellationToken cancellationToken)
    {
        var read = await settings.Read<int>(settingName, null, null, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is not { } stated)
            return read.PassUp<int>();

        return stated.TryGetValue(out var number)
            ? Result<int>.Succeeded(number)
            : Failure.From(PipelineRunClaimLog<TOwner>.SettingNotUsable(logger, settingName, reason));
    }

    [ReturnsResultCodes(60860)]
    private static Result<PipelineRunClaimSettings> Refused<TOwner>(ILogger<TOwner> logger, string setting, string reason)
        => Failure.From(PipelineRunClaimLog<TOwner>.SettingNotUsable(logger, setting, reason));
}
