using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Resiliency.Abstractions;
using Fdw.Services.Resiliency.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Resiliency;

/// <summary>
/// Default implementation of <see cref="IResiliencyExecutor"/>.
/// Resolves the policy configuration via <see cref="IResiliencyPolicyProvider"/>,
/// dispatches to the registered <see cref="IResiliencyType"/> via <see cref="ResiliencyTypes"/>,
/// and wraps the stage delegate.
/// </summary>
public sealed class ResiliencyExecutor : IResiliencyExecutor
{
    private readonly IResiliencyPolicyProvider _policyProvider;
    private readonly ILogger<ResiliencyExecutor> _logger;

    /// <summary>Initializes a new instance of <see cref="ResiliencyExecutor"/>.</summary>
    public ResiliencyExecutor(
        IResiliencyPolicyProvider policyProvider,
        ILogger<ResiliencyExecutor>? logger = null)
    {
        _policyProvider = policyProvider;
        _logger = logger ?? NullLogger<ResiliencyExecutor>.Instance;
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Execute(
        Guid? policyId,
        Func<CancellationToken, Task<Result>> runStage,
        IResiliencyExecutionContext ctx,
        CancellationToken cancellationToken)
    {
        ResiliencyLog<ResiliencyExecutor>.ResiliencyExecutorStarted(_logger, ctx.ExecutionId, ctx.StageId, policyId);

        if (policyId is null)
        {
            ResiliencyLog<ResiliencyExecutor>.PolicyNotFound(_logger, ctx.ExecutionId, "(none — pass-through)");
            return await runStage(cancellationToken).ConfigureAwait(false);
        }

        var configResult = await _policyProvider.Get(policyId.Value, cancellationToken)
            .ConfigureAwait(false);

        // Why Caused: the read passes up whole, so a cancel stays cancelled, never this not-found (FDW-6830).
        if (!configResult.HasSucceeded(out var configResultValue))
        {
            return configResult.Caused(ResiliencyLog<ResiliencyExecutor>.PolicyNotFound(_logger, ctx.ExecutionId, policyId.Value.ToString("N"))).WithoutValue();
        }

        if (configResultValue is null)
        {
            return Failure.From(ResiliencyLog<ResiliencyExecutor>.PolicyNotFound(_logger, ctx.ExecutionId, policyId.Value.ToString("N")));
        }

        var config = configResultValue as ResiliencyConfiguration;
        if (config is null) { return Failure.From(ResiliencyLog<ResiliencyExecutor>.PolicyNotFound(_logger, ctx.ExecutionId, policyId.Value.ToString("N"))); }
        var implementation = ResiliencyTypes.ByName(config.Implementation);

        if (implementation == ResiliencyTypes.NotFound)
        {
            return Failure.From(ResiliencyLog<ResiliencyExecutor>.StrategyNotFound(
                _logger, ctx.ExecutionId, config.Implementation));
        }

        ResiliencyLog<ResiliencyExecutor>.PolicyResolved(_logger, ctx.ExecutionId, policyId.Value, config.Implementation);
        ResiliencyLog<ResiliencyExecutor>.StrategyDispatched(_logger, ctx.ExecutionId, config.Implementation);

        try
        {
            var result = await implementation.Execute(runStage, config, ctx, cancellationToken)
                .ConfigureAwait(false);

            if (result.IsSuccess)
                ResiliencyLog<ResiliencyExecutor>.AttemptSucceeded(_logger, ctx.ExecutionId, ctx.AttemptNumber);
            else if (result.IsFailure)
                ResiliencyLog<ResiliencyExecutor>.AttemptFailed(_logger, ctx.ExecutionId, ctx.AttemptNumber, result.FailureReason().Message);

            return result;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The caller's cancel is not a failure: it passes up as cancelled and nothing retries it (FDW-6065).
            return Cancelled.From(ResiliencyLog<ResiliencyExecutor>.StageCancelled(_logger, ctx.ExecutionId, ctx.StageId));
        }
        catch (Exception ex)
        {
            return Failure.From(ResiliencyLog<ResiliencyExecutor>.ResiliencyExecutorException(_logger, ex, ctx.ExecutionId, ctx.StageId));
        }
    }
}
