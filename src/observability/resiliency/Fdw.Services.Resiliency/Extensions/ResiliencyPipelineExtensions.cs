using System;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Polly;
using Polly.CircuitBreaker;
using Polly.Retry;
using Polly.Timeout;
using Fdw.Results;
using Fdw.Services.Resiliency.Abstractions;
using Fdw.Services.Resiliency.Logging;

namespace Fdw.Services.Resiliency.Extensions;

/// <summary>
/// Extension methods for creating Polly ResiliencePipeline instances from IResiliencyPolicy configurations.
/// </summary>
public static class ResiliencyPipelineExtensions
{
    /// <summary>
    /// Creates a Polly ResiliencePipeline from the resiliency policy configuration.
    /// </summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="policy">The resiliency policy configuration.</param>
    /// <param name="logger">Optional logger for pipeline events.</param>
    /// <param name="operationName">The operation name the log lines carry. Defaults to policy name.</param>
    /// <returns>A configured ResiliencePipeline instance.</returns>
    public static ResiliencePipeline Create<TOwner>(
        this IResiliencyPolicy policy,
        string operationName,
        ILogger<TOwner>? logger = null)
    {
        if (logger != null)
        {
            ResiliencyLog<TOwner>.CreatingPipeline(logger, policy.Name);
        }

        var builder = new ResiliencePipelineBuilder()
            .AddRetry(CreateRetryOptions(policy, logger, operationName))
            .AddCircuitBreaker(CreateCircuitBreakerOptions(policy, logger, operationName))
            .AddTimeout(CreateTimeoutOptions(policy, logger, operationName));

        var pipeline = builder.Build();

        if (logger != null)
        {
            ResiliencyLog<TOwner>.PolicyRegistered(logger, policy.Name, policy.MaxRetries);
        }

        return pipeline;
    }

    /// <summary>
    /// Creates a generic Polly ResiliencePipeline{TResult} from the resiliency policy configuration.
    /// </summary>
    /// <typeparam name="TResult">The result type for the pipeline.</typeparam>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="policy">The resiliency policy configuration.</param>
    /// <param name="logger">Optional logger for pipeline events.</param>
    /// <param name="operationName">The operation name the log lines carry. Defaults to policy name.</param>
    /// <returns>A configured ResiliencePipeline{TResult} instance.</returns>
    public static ResiliencePipeline<TResult> CreatePipeline<TResult, TOwner>(
        this IResiliencyPolicy policy,
        string operationName,
        ILogger<TOwner>? logger = null)
    {
        if (logger != null)
        {
            ResiliencyLog<TOwner>.CreatingPipeline(logger, policy.Name);
        }

        var builder = new ResiliencePipelineBuilder<TResult>()
            .AddRetry(CreateGenericRetryOptions<TResult, TOwner>(policy, logger, operationName))
            .AddCircuitBreaker(CreateGenericCircuitBreakerOptions<TResult, TOwner>(policy, logger, operationName))
            .AddTimeout(CreateTimeoutOptions(policy, logger, operationName));

        var pipeline = builder.Build();

        if (logger != null)
        {
            ResiliencyLog<TOwner>.PolicyRegistered(logger, policy.Name, policy.MaxRetries);
        }

        return pipeline;
    }

    /// <summary>
    /// Executes an operation with resiliency using the policy configuration.
    /// </summary>
    /// <typeparam name="TResult">The result type.</typeparam>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="policy">The resiliency policy configuration.</param>
    /// <param name="operation">The operation to execute.</param>
    /// <param name="logger">Optional logger for pipeline events.</param>
    /// <param name="operationName">The operation name the log lines carry.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A result containing the operation output or error information.</returns>
    [ReturnsResultCodes(91000)]
    public static async Task<Result<TResult>> Execute<TResult, TOwner>(
        this IResiliencyPolicy policy,
        Func<CancellationToken, Task<TResult>> operation,
        string operationName,
        ILogger<TOwner>? logger = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var pipeline = policy.CreatePipeline<TResult, TOwner>(operationName, logger);
            var result = await pipeline.ExecuteAsync(
                async ct => await operation(ct).ConfigureAwait(false),
                cancellationToken).ConfigureAwait(false);

            if (logger != null)
            {
                ResiliencyLog<TOwner>.OperationSucceededAfterRetry(logger, operationName, 1);
            }

            return result is null ? Result<TResult>.NoValue() : Result<TResult>.Succeeded(result);
        }
        catch (TimeoutRejectedException ex)
        {
            var effectiveLogger = logger ?? NullLogger<TOwner>.Instance;
            ResiliencyLog<TOwner>.OperationTimedOut(effectiveLogger, operationName, 30);
            return Failure.From(ResiliencyLog<TOwner>.PipelineExecutionException(effectiveLogger, ex, operationName));
        }
        catch (BrokenCircuitException ex)
        {
            var effectiveLogger = logger ?? NullLogger<TOwner>.Instance;
            ResiliencyLog<TOwner>.CircuitBreakerRejected(effectiveLogger, operationName);
            return Failure.From(ResiliencyLog<TOwner>.PipelineExecutionException(effectiveLogger, ex, operationName));
        }
        catch (Exception ex)
        {
            var effectiveLogger = logger ?? NullLogger<TOwner>.Instance;
            return Failure.From(ResiliencyLog<TOwner>.PipelineExecutionException(effectiveLogger, ex, operationName));
        }
    }

    /// <summary>
    /// Executes an operation with resiliency using the policy configuration.
    /// </summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="policy">The resiliency policy configuration.</param>
    /// <param name="operation">The operation to execute.</param>
    /// <param name="logger">Optional logger for pipeline events.</param>
    /// <param name="operationName">The operation name the log lines carry.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A result indicating success or error information.</returns>
    [ReturnsResultCodes(91000)]
    public static async Task<Result> Execute<TOwner>(
        this IResiliencyPolicy policy,
        Func<CancellationToken, Task> operation,
        string operationName,
        ILogger<TOwner>? logger = null,
        CancellationToken cancellationToken = default)
    {
        var effectiveLogger = logger ?? NullLogger<TOwner>.Instance;

        try
        {
            var pipeline = policy.Create(operationName, logger);
            await pipeline.ExecuteAsync(
                async ct =>
                {
                    await operation(ct).ConfigureAwait(false);
                },
                cancellationToken).ConfigureAwait(false);

            ResiliencyLog<TOwner>.OperationSucceededAfterRetry(effectiveLogger, operationName, 1);
            return Result.Succeeded();
        }
        catch (TimeoutRejectedException ex)
        {
            ResiliencyLog<TOwner>.OperationTimedOut(effectiveLogger, operationName, 30);
            return Failure.From(ResiliencyLog<TOwner>.PipelineExecutionException(effectiveLogger, ex, operationName));
        }
        catch (BrokenCircuitException ex)
        {
            ResiliencyLog<TOwner>.CircuitBreakerRejected(effectiveLogger, operationName);
            return Failure.From(ResiliencyLog<TOwner>.PipelineExecutionException(effectiveLogger, ex, operationName));
        }
        catch (Exception ex)
        {
            return Failure.From(ResiliencyLog<TOwner>.PipelineExecutionException(effectiveLogger, ex, operationName));
        }
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // Private Helper Methods
    // ═══════════════════════════════════════════════════════════════════════════

    private static RetryStrategyOptions CreateRetryOptions<TOwner>(
        IResiliencyPolicy policy,
        ILogger<TOwner>? logger,
        string operationName)
    {
        return new RetryStrategyOptions
        {
            MaxRetryAttempts = policy.MaxRetries,
            Delay = policy.InitialDelay,
            MaxDelay = policy.MaxDelay,
            BackoffType = DelayBackoffType.Exponential,
            UseJitter = true,
            OnRetry = CreateRetryCallback(logger, operationName, policy.MaxRetries)
        };
    }

    private static RetryStrategyOptions<TResult> CreateGenericRetryOptions<TResult, TOwner>(
        IResiliencyPolicy policy,
        ILogger<TOwner>? logger,
        string operationName)
    {
        return new RetryStrategyOptions<TResult>
        {
            MaxRetryAttempts = policy.MaxRetries,
            Delay = policy.InitialDelay,
            MaxDelay = policy.MaxDelay,
            BackoffType = DelayBackoffType.Exponential,
            UseJitter = true,
            OnRetry = CreateGenericRetryCallback<TResult, TOwner>(logger, operationName, policy.MaxRetries)
        };
    }

    private static CircuitBreakerStrategyOptions CreateCircuitBreakerOptions<TOwner>(
        IResiliencyPolicy policy,
        ILogger<TOwner>? logger,
        string operationName)
    {
        return new CircuitBreakerStrategyOptions
        {
            FailureRatio = 0.5,
            MinimumThroughput = policy.CircuitBreakerThreshold,
            SamplingDuration = TimeSpan.FromSeconds(30),
            BreakDuration = policy.CircuitBreakerDuration,
            OnOpened = CreateCircuitOpenedCallback(logger, operationName, policy.CircuitBreakerDuration),
            OnClosed = CreateCircuitClosedCallback(logger, operationName),
            OnHalfOpened = CreateCircuitHalfOpenedCallback(logger, operationName)
        };
    }

    private static CircuitBreakerStrategyOptions<TResult> CreateGenericCircuitBreakerOptions<TResult, TOwner>(
        IResiliencyPolicy policy,
        ILogger<TOwner>? logger,
        string operationName)
    {
        return new CircuitBreakerStrategyOptions<TResult>
        {
            FailureRatio = 0.5,
            MinimumThroughput = policy.CircuitBreakerThreshold,
            SamplingDuration = TimeSpan.FromSeconds(30),
            BreakDuration = policy.CircuitBreakerDuration,
            OnOpened = CreateGenericCircuitOpenedCallback<TResult, TOwner>(logger, operationName, policy.CircuitBreakerDuration),
            OnClosed = CreateGenericCircuitClosedCallback<TResult, TOwner>(logger, operationName),
            OnHalfOpened = CreateGenericCircuitHalfOpenedCallback<TResult, TOwner>(logger, operationName)
        };
    }

    private static TimeoutStrategyOptions CreateTimeoutOptions<TOwner>(
        IResiliencyPolicy policy,
        ILogger<TOwner>? logger,
        string operationName)
    {
        // Use a reasonable default timeout based on the policy's max delay and retries
        var timeout = TimeSpan.FromSeconds(Math.Max(30, policy.MaxDelay.TotalSeconds * (policy.MaxRetries + 1)));

        if (logger != null)
        {
            ResiliencyLog<TOwner>.TimeoutConfigured(logger, (int)timeout.TotalSeconds, operationName);
        }

        return new TimeoutStrategyOptions
        {
            Timeout = timeout,
            OnTimeout = CreateTimeoutCallback(logger, operationName)
        };
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // Callback Factory Methods
    // ═══════════════════════════════════════════════════════════════════════════

    [ExcludeFromCodeCoverage(Justification = "Retry callback - tested via integration tests")]
    private static Func<OnRetryArguments<object>, ValueTask> CreateRetryCallback<TOwner>(
        ILogger<TOwner>? logger,
        string operationName,
        int maxRetries)
    {
        return args =>
        {
            if (logger != null)
            {
                ResiliencyLog<TOwner>.RetryAttempt(logger, args.AttemptNumber, maxRetries, operationName);
                ResiliencyLog<TOwner>.RetryDelayApplied(logger, args.RetryDelay.TotalMilliseconds, operationName);
            }
            return ValueTask.CompletedTask;
        };
    }

    [ExcludeFromCodeCoverage(Justification = "Retry callback - tested via integration tests")]
    private static Func<OnRetryArguments<TResult>, ValueTask> CreateGenericRetryCallback<TResult, TOwner>(
        ILogger<TOwner>? logger,
        string operationName,
        int maxRetries)
    {
        return args =>
        {
            if (logger != null)
            {
                ResiliencyLog<TOwner>.RetryAttempt(logger, args.AttemptNumber, maxRetries, operationName);
                ResiliencyLog<TOwner>.RetryDelayApplied(logger, args.RetryDelay.TotalMilliseconds, operationName);
            }
            return ValueTask.CompletedTask;
        };
    }

    [ExcludeFromCodeCoverage(Justification = "Circuit breaker callback - tested via integration tests")]
    private static Func<OnCircuitOpenedArguments<object>, ValueTask> CreateCircuitOpenedCallback<TOwner>(
        ILogger<TOwner>? logger,
        string operationName,
        TimeSpan duration)
    {
        return _ =>
        {
            if (logger != null)
            {
                ResiliencyLog<TOwner>.CircuitBreakerOpened(logger, operationName, (int)duration.TotalSeconds);
            }
            return ValueTask.CompletedTask;
        };
    }

    [ExcludeFromCodeCoverage(Justification = "Circuit breaker callback - tested via integration tests")]
    private static Func<OnCircuitOpenedArguments<TResult>, ValueTask> CreateGenericCircuitOpenedCallback<TResult, TOwner>(
        ILogger<TOwner>? logger,
        string operationName,
        TimeSpan duration)
    {
        return _ =>
        {
            if (logger != null)
            {
                ResiliencyLog<TOwner>.CircuitBreakerOpened(logger, operationName, (int)duration.TotalSeconds);
            }
            return ValueTask.CompletedTask;
        };
    }

    [ExcludeFromCodeCoverage(Justification = "Circuit breaker callback - tested via integration tests")]
    private static Func<OnCircuitClosedArguments<object>, ValueTask> CreateCircuitClosedCallback<TOwner>(
        ILogger<TOwner>? logger,
        string operationName)
    {
        return _ =>
        {
            if (logger != null)
            {
                ResiliencyLog<TOwner>.CircuitBreakerClosed(logger, operationName);
            }
            return ValueTask.CompletedTask;
        };
    }

    [ExcludeFromCodeCoverage(Justification = "Circuit breaker callback - tested via integration tests")]
    private static Func<OnCircuitClosedArguments<TResult>, ValueTask> CreateGenericCircuitClosedCallback<TResult, TOwner>(
        ILogger<TOwner>? logger,
        string operationName)
    {
        return _ =>
        {
            if (logger != null)
            {
                ResiliencyLog<TOwner>.CircuitBreakerClosed(logger, operationName);
            }
            return ValueTask.CompletedTask;
        };
    }

    [ExcludeFromCodeCoverage(Justification = "Circuit breaker callback - tested via integration tests")]
    private static Func<OnCircuitHalfOpenedArguments, ValueTask> CreateCircuitHalfOpenedCallback<TOwner>(
        ILogger<TOwner>? logger,
        string operationName)
    {
        return _ =>
        {
            if (logger != null)
            {
                ResiliencyLog<TOwner>.CircuitBreakerHalfOpen(logger, operationName);
            }
            return ValueTask.CompletedTask;
        };
    }

    [ExcludeFromCodeCoverage(Justification = "Circuit breaker callback - tested via integration tests")]
    private static Func<OnCircuitHalfOpenedArguments, ValueTask> CreateGenericCircuitHalfOpenedCallback<TResult, TOwner>(
        ILogger<TOwner>? logger,
        string operationName)
    {
        return _ =>
        {
            if (logger != null)
            {
                ResiliencyLog<TOwner>.CircuitBreakerHalfOpen(logger, operationName);
            }
            return ValueTask.CompletedTask;
        };
    }

    [ExcludeFromCodeCoverage(Justification = "Timeout callback - tested via integration tests")]
    private static Func<OnTimeoutArguments, ValueTask> CreateTimeoutCallback<TOwner>(
        ILogger<TOwner>? logger,
        string operationName)
    {
        return args =>
        {
            if (logger != null)
            {
                ResiliencyLog<TOwner>.OperationTimedOut(logger, operationName, (int)args.Timeout.TotalSeconds);
            }
            return ValueTask.CompletedTask;
        };
    }
}
