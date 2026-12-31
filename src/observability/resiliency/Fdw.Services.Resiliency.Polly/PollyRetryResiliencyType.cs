using Fdw.Configuration;
using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.MessageLogging;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Resiliency;
using Fdw.Services.Resiliency.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Polly;
using Polly.Retry;
using Polly.Timeout;

namespace Fdw.Services.Resiliency.Polly;

/// <summary>
/// PollyRetry resiliency strategy. Wraps stage execution in a Polly ResiliencePipeline
/// configured from <see cref="PollyRetryResiliencyConfiguration"/>.
/// </summary>
/// <remarks>
/// Supports: exponential/fixed/random backoff, optional jitter, optional circuit-breaker,
/// optional per-attempt timeout. All retry intelligence is encapsulated here;
/// the orchestrator simply calls Execute and awaits the result.
/// </remarks>
[TypeOption(typeof(ResiliencyTypes), "PollyRetry")]
public sealed class PollyRetryResiliencyType : ResiliencyTypeBase
{
    /// <summary>Initializes a new instance of <see cref="PollyRetryResiliencyType"/>.</summary>
    public PollyRetryResiliencyType()
        : base(
            name: "PollyRetry",
            displayName: "Polly Retry",
            description: "Retry with configurable backoff, optional circuit-breaker, and timeout.")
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
        var logger = ctx is ILoggerProvider lp
            ? lp.CreateLogger(nameof(PollyRetryResiliencyType)).ForOwner<PollyRetryResiliencyType>()
            : NullLogger<PollyRetryResiliencyType>.Instance;

        if (config is not PollyRetryResiliencyConfiguration pollyConfig)
        {
            return Failure.From(PollyRetryLog<PollyRetryResiliencyType>.WrongConfigurationType(logger, config.GetType().Name));
        }

        var refusal = Refusal(pollyConfig, logger);
        if (refusal is not null)
        {
            return Failure.From(refusal);
        }

        var maxRetries = pollyConfig.MaxRetries!.Value;
        var pipeline = BuildPipeline(pollyConfig, ToDelayBackoffType(pollyConfig.BackoffKind!)!.Value);
        try
        {
            // Why the result as Polly ends with it: a failure is always thrown into the retry, and when the retries run out Polly throws the
            // last one, so what Polly returns is a success or a cancelled stage.
            return await pipeline.ExecuteAsync(
                async (ct) =>
                {
                    var stageResult = await runStage(ct).ConfigureAwait(false);

                    if (!stageResult.IsSuccess)
                    {
                        // Why the throw: a stage that did not succeed because its token was cancelled was stopped by the timeout or by the
                        // caller. Thrown, the timeout's own cancel becomes its timeout and the caller's is caught below as cancelled.
                        ct.ThrowIfCancellationRequested();

                        // Why the status: only a failure is retried. A stage that was cancelled is returned as it is, so Polly ends with it
                        // and it passes up cancelled (FDW-6065).
                        if (stageResult.IsFailure)
                        {
                            throw new ResiliencyRetryException(stageResult);
                        }
                    }

                    return stageResult;
                }, cancellationToken)
            .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The caller's cancel is not a failure: it ends the retries and passes up as cancelled (FDW-6065).
            return Cancelled.From(PollyRetryLog<PollyRetryResiliencyType>.StageCancelled(logger, ctx.ExecutionId));
        }
        catch (ResiliencyRetryException ex) when (ex.Refusal is { } lastFailure)
        {
            return lastFailure.Caused(PollyRetryLog<PollyRetryResiliencyType>.RetriesExhausted(
                    logger,
                    ctx.ExecutionId,
                    maxRetries,
                    ex.Message));
        }
    }

    // Why a refusal: every value of a policy is its definer's to state (FDW-3931): none has a
    // default. The first one left out, or a backoff kind that is not one, is named.
    [ReturnsResultCodeRange(21001, 21002)]
    private static IGenericMessage? Refusal(PollyRetryResiliencyConfiguration config, ILogger<PollyRetryResiliencyType> logger)
    {
        var unstated = config.MaxRetries is null ? nameof(config.MaxRetries)
            : config.BackoffKind is null ? nameof(config.BackoffKind)
            : config.BaseDelayMs is null ? nameof(config.BaseDelayMs)
            : config.MaxDelayMs is null ? nameof(config.MaxDelayMs)
            : null;
        if (unstated is not null)
        {
            return PollyRetryLog<PollyRetryResiliencyType>.PolicyValueNotStated(logger, config.Name, unstated);
        }

        return ToDelayBackoffType(config.BackoffKind!) is null ? PollyRetryLog<PollyRetryResiliencyType>.BackoffKindUnknown(logger, config.Name, config.BackoffKind!) : null;
    }

    private static ResiliencePipeline<Result> BuildPipeline(
        PollyRetryResiliencyConfiguration config, DelayBackoffType backoff)
    {
        var builder = new ResiliencePipelineBuilder<Result>();

        if (config.TimeoutSeconds.HasValue)
        {
            builder.AddTimeout(TimeSpan.FromSeconds(config.TimeoutSeconds.Value));
        }

        builder.AddRetry(new RetryStrategyOptions<Result>
        {
            MaxRetryAttempts = config.MaxRetries!.Value,
            Delay = TimeSpan.FromMilliseconds(config.BaseDelayMs!.Value),
            MaxDelay = TimeSpan.FromMilliseconds(config.MaxDelayMs!.Value),
            BackoffType = backoff,
            UseJitter = config.JitterPercent.HasValue && config.JitterPercent.Value > 0,
            ShouldHandle = new PredicateBuilder<Result>()
                .Handle<ResiliencyRetryException>()
        });

        return builder.Build();
    }

    // The backoff a kind names; null for a name that is not a kind, which the strategy refuses rather than reading as Exponential.
    private static DelayBackoffType? ToDelayBackoffType(string backoffKind)
    {
        if (string.Equals(backoffKind, "Fixed", StringComparison.OrdinalIgnoreCase))
            return DelayBackoffType.Constant;
        if (string.Equals(backoffKind, "Random", StringComparison.OrdinalIgnoreCase))
            return DelayBackoffType.Linear;
        if (string.Equals(backoffKind, "Exponential", StringComparison.OrdinalIgnoreCase))
            return DelayBackoffType.Exponential;
        return null;
    }
}
