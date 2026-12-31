using Fdw.Configuration;
using System;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.MessageLogging;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Resiliency;
using Fdw.Services.Resiliency.Abstractions;
using Fdw.Services.Resiliency.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Resiliency.RetryNotify;

/// <summary>
/// RetryNotify resiliency strategy. Retries N times with configurable backoff;
/// on terminal failure, publishes a notification via the configured target.
/// </summary>
[TypeOption(typeof(ResiliencyTypes), "RetryNotify")]
public sealed class RetryNotifyResiliencyType : ResiliencyTypeBase
{
    // The backoff kinds a policy may name; any other is refused, never read as Exponential (FDW-3931).
    private static readonly System.Collections.Generic.HashSet<string> BackoffKinds =
        new(StringComparer.OrdinalIgnoreCase) { "Exponential", "Fixed", "Random" };

    /// <summary>Initializes a new instance of <see cref="RetryNotifyResiliencyType"/>.</summary>
    public RetryNotifyResiliencyType()
        : base(
            name: "RetryNotify",
            displayName: "Retry with Notification",
            description: "N retries with backoff, then notify on terminal failure.")
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result> Execute(
        Func<CancellationToken, Task<Result>> runStage,
        IGenericConfiguration config,
        IResiliencyExecutionContext ctx,
        CancellationToken cancellationToken)
    {
        if (config is not RetryNotifyResiliencyConfiguration rnConfig)
        {
            return Failure.From(RetryNotifyLog<RetryNotifyResiliencyType>.WrongConfigurationType(NullLogger<RetryNotifyResiliencyType>.Instance, config.GetType().Name));
        }

        if (ctx is not IRetryNotifyResiliencyContext rnCtx)
        {
            return Failure.From(RetryNotifyLog<RetryNotifyResiliencyType>.WrongContextType(NullLogger<RetryNotifyResiliencyType>.Instance, ctx.ExecutionId, ctx.GetType().Name));
        }

        var refusal = Refusal(rnConfig, rnCtx.Logger.ForOwner<RetryNotifyResiliencyType>());
        if (refusal is not null)
        {
            return Failure.From(refusal);
        }

        var maxRetries = rnConfig.MaxRetries!.Value;
        // A success until an attempt runs: the loop returns on every success, so a success after it means no attempt ran.
        var last = Result.Succeeded();

        for (var attempt = 0; attempt <= maxRetries; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var attemptResult = await runStage(cancellationToken).ConfigureAwait(false);
            last = attemptResult;

            if (attemptResult.IsSuccess)
                return attemptResult;

            // Only a failure is retried, read by its status (FDW-6065): a stage that was cancelled is not a failure, so it ends the retries and passes up whole.
            // IsFailure cannot tell it apart until FDW-6067.
            if (!attemptResult.IsFailure)
                return attemptResult;

            if (attempt < maxRetries)
            {
                ResiliencyLog<RetryNotifyResiliencyType>.AttemptFailed(
                    rnCtx.Logger.ForOwner<RetryNotifyResiliencyType>(), ctx.ExecutionId, attempt,
                    attemptResult.FailureReason().Message);

                // Apply backoff delay before the next attempt.
                var delay = CalculateDelay(rnConfig, attempt);
                await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
            }
        }

        // Why before the notification: a MaxRetries below zero runs no attempt, so no stage failed and there is nothing to
        // notify about. The loop returns on success, so a result here is the last attempt's failure.
        if (last.IsSuccess)
        {
            return Failure.From(RetryNotifyLog<RetryNotifyResiliencyType>.RetriesExhausted(
                    rnCtx.Logger.ForOwner<RetryNotifyResiliencyType>(), ctx.ExecutionId, maxRetries, "Stage failed after max retries"));
        }

        if (!last.IsFailure)
            return last;

        // Terminal failure — all retries exhausted.
        ResiliencyLog<RetryNotifyResiliencyType>.MaxRetriesExceeded(rnCtx.Logger.ForOwner<RetryNotifyResiliencyType>(), ctx.ExecutionId, maxRetries);

        // Send notification.
        await rnCtx.NotifyTerminalFailure(
            rnConfig.NotificationTargetId,
            ctx.ExecutionId,
            last.FailureReason().Message,
            cancellationToken).ConfigureAwait(false);

        ResiliencyLog<RetryNotifyResiliencyType>.NotificationSent(rnCtx.Logger.ForOwner<RetryNotifyResiliencyType>(), ctx.ExecutionId, rnConfig.NotificationTargetId);

        return last;
    }

    // Why a refusal: every value of a policy is its definer's to state (FDW-3931): none has a
    // default. The first one left out, or a backoff kind that is not one, is named.
    [ReturnsResultCodeRange(21002, 21003)]
    private static IGenericMessage? Refusal(RetryNotifyResiliencyConfiguration config, ILogger<RetryNotifyResiliencyType> logger)
    {
        var unstated = config.MaxRetries is null ? nameof(config.MaxRetries)
            : config.BackoffKind is null ? nameof(config.BackoffKind)
            : config.BaseDelayMs is null ? nameof(config.BaseDelayMs)
            : config.MaxDelayMs is null ? nameof(config.MaxDelayMs)
            : null;
        if (unstated is not null)
        {
            return RetryNotifyLog<RetryNotifyResiliencyType>.PolicyValueNotStated(logger, config.Name, unstated);
        }

        return BackoffKinds.Contains(config.BackoffKind!) ? null : RetryNotifyLog<RetryNotifyResiliencyType>.BackoffKindUnknown(logger, config.Name, config.BackoffKind!);
    }

    // Refusal has checked every value and the kind before a delay is worked out.
    private static TimeSpan CalculateDelay(RetryNotifyResiliencyConfiguration config, int attempt)
    {
        var baseMs = config.BaseDelayMs!.Value;
        if (string.Equals(config.BackoffKind, "Fixed", StringComparison.OrdinalIgnoreCase))
            return TimeSpan.FromMilliseconds(baseMs);

        if (string.Equals(config.BackoffKind, "Random", StringComparison.OrdinalIgnoreCase))
        {
            var jitter = RandomNumberGenerator.GetInt32(0, Math.Max(1, baseMs));
            return TimeSpan.FromMilliseconds(baseMs + jitter);
        }

        var exponentialMs = (int)Math.Min(Math.Pow(2, attempt) * baseMs, config.MaxDelayMs!.Value);
        return TimeSpan.FromMilliseconds(exponentialMs);
    }
}
