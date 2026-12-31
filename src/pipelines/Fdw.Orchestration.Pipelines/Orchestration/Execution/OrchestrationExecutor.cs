using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Orchestration.Abstractions;
using Fdw.Orchestration.Abstractions.Caching;
using Fdw.Orchestration.Abstractions.Logging;
using Fdw.Orchestration.Abstractions.Resilience;
using Fdw.Orchestration.Abstractions.Results;
using Fdw.Orchestration.Abstractions.TypeCollections.BackoffStrategyOptions;
using Fdw.Orchestration.Abstractions.TypeCollections.ErrorHandlingModeOptions;
using Fdw.Orchestration.Abstractions.TypeCollections.ExecutionStatusOptions;
using Fdw.Orchestration.Caching;
using Fdw.Results;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Polly;
using Fdw.Orchestration.Abstractions.TypeCollections;
using Fdw.Conventions;

namespace Fdw.Orchestration.Execution;

/// <summary>
/// Executes orchestrations with step sequencing, error handling, retry logic, and resilience.
/// </summary>
/// <remarks>
/// The executor handles:
/// - Step dependency resolution using topological sort
/// - Error handling mode dispatch (StopOnError, SkipAndContinue, RetryWithBackoff, RedirectToDeadLetter)
/// - Resilience pipeline integration via <see cref="IResiliencePipelineFactory"/>
/// - State tracking for pause/resume/cancel operations
/// - Metrics aggregation across all steps
/// </remarks>
public class OrchestrationExecutor : IOrchestrationExecutor
{
    /// <summary>How a step that states no error handling is run when its policy states none either: the execution stops.</summary>
    [PlatformDefault]
    private static IErrorHandlingMode DefaultErrorHandling => ErrorHandlingModes.ByName("StopOnError");

    /// <summary>
    /// How long a cacheable step's result is kept when the execution policy sets no duration of its
    /// own. A deployment sets this before the host starts.
    /// </summary>
    [PlatformDefault]
    public static TimeSpan DefaultResultCacheDuration { get; set; } = TimeSpan.FromHours(1);

    private readonly IResiliencePipelineFactory _resilienceFactory;
    private readonly IOrchestrationCache? _cache;
    private readonly ILogger<OrchestrationExecutor> _logger;
    private readonly IServiceProvider _serviceProvider;

    // Track active executions for pause/resume/cancel
    private readonly ConcurrentDictionary<string, ExecutionState> _activeExecutions = new(StringComparer.Ordinal);

    /// <summary>
    /// Initializes a new instance of the <see cref="OrchestrationExecutor"/> class.
    /// </summary>
    /// <param name="resilienceFactory">The resilience pipeline factory.</param>
    /// <param name="serviceProvider">The service provider for resolving dependencies.</param>
    /// <param name="cache">Optional orchestration cache.</param>
    /// <param name="logger">Optional logger.</param>
    public OrchestrationExecutor(
        IResiliencePipelineFactory resilienceFactory,
        IServiceProvider serviceProvider,
        IOrchestrationCache? cache = null,
        ILogger<OrchestrationExecutor>? logger = null)
    {
        _resilienceFactory = resilienceFactory;
        _serviceProvider = serviceProvider;
        _cache = cache;
        _logger = logger ?? NullLogger<OrchestrationExecutor>.Instance;
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IOrchestrationResult>> Execute(
        IOrchestration orchestration,
        IOrchestrationContext context,
        CancellationToken cancellationToken = default)
    {
        OrchestrationLogger<OrchestrationExecutor>.OrchestrationStarted(
            _logger,
            context.ExecutionId.ToString(),
            orchestration.OrchestrationId,
            orchestration.Name);

        var validationResult = await ValidateOrchestration(orchestration, context, cancellationToken).ConfigureAwait(false);
        if (!validationResult.HasSucceeded(out _))
            return validationResult;

        var (state, result) = InitializeExecution(context, orchestration);

        try
        {
            return await ExecuteOrchestrationCore(orchestration, context, state, result, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException ex)
        {
            _ = ex;
            return HandleCancellation(result, context, orchestration);
        }
        catch (Exception ex)
        {
            return HandleExecutionException(result, context, orchestration, ex);
        }
        finally
        {
            _activeExecutions.TryRemove(context.ExecutionId.ToString(), out _);
        }
    }

    [ReturnsResultCodes]
    private async Task<Result<IOrchestrationResult>> ExecuteOrchestrationCore(
        IOrchestration orchestration,
        IOrchestrationContext context,
        ExecutionState state,
        OrchestrationResult result,
        CancellationToken cancellationToken)
    {
        var executionOrder = ResolveExecutionOrder(orchestration);

        var stepResults = await ExecuteStepsInOrder(
            executionOrder,
            state,
            context,
            result,
            cancellationToken).ConfigureAwait(false);

        if (stepResults == null)
            return Result<IOrchestrationResult>.Succeeded(result);

        if (context is OrchestrationExecutionContext finalContext)
            finalContext.SetCurrentStep(null);

        CompleteFinalResult(result, stepResults, context);

        return Result<IOrchestrationResult>.Succeeded(result);
    }

    [ReturnsResultCodes]
    private Result<IOrchestrationResult> HandleCancellation(
        OrchestrationResult result,
        IOrchestrationContext context,
        IOrchestration orchestration)
    {
        OrchestrationLogger<OrchestrationExecutor>.OrchestrationCancelled(_logger, context.ExecutionId.ToString(), orchestration.OrchestrationId);
        result.Complete(
            ExecutionStatuses.ByName("Cancelled"),
            "Execution was cancelled");

        return Result<IOrchestrationResult>.Succeeded(result);
    }

    [ReturnsResultCodes(70001)]
    private Result<IOrchestrationResult> HandleExecutionException(
        OrchestrationResult result,
        IOrchestrationContext context,
        IOrchestration orchestration,
        Exception ex)
    {
        OrchestrationLogger<OrchestrationExecutor>.OrchestrationFailed(
            _logger,
            ex,
            context.ExecutionId.ToString(),
            orchestration.OrchestrationId,
            null,
            ex.Message);

        result.Complete(
            ExecutionStatuses.ByName("Failed"),
            ex.Message,
            ex);

        return Failure.From(OrchestrationResultCodes.ByName("ExecutionFailed"),
            _logger, ResultDetails.Create().With("ErrorMessage", ex.Message));
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IOrchestrationResult>> ValidateOrchestration(
        IOrchestration orchestration,
        IOrchestrationContext context,
        CancellationToken cancellationToken)
    {
        var validationResult = await orchestration.Validate(cancellationToken).ConfigureAwait(false);
        if (validationResult.IsCancelled)
        {
            return validationResult.PassUp<IOrchestrationResult>();
        }

        if (!validationResult.IsSuccess)
        {
            return validationResult.Chain(OrchestrationResultCodes.ByName("ValidationFailed"),
                _logger, ResultDetails.Create().With("ValidationMessage", validationResult.CurrentMessage)).PassUp<IOrchestrationResult>();
        }

        return Result<IOrchestrationResult>.NoValue();
    }

    private (ExecutionState State, OrchestrationResult Result) InitializeExecution(
        IOrchestrationContext context,
        IOrchestration orchestration)
    {
        var executionIdString = context.ExecutionId.ToString();
        var state = new ExecutionState(executionIdString, orchestration.OrchestrationId);
        _activeExecutions[executionIdString] = state;

        var result = new OrchestrationResult(
            executionIdString,
            orchestration.OrchestrationId,
            ExecutionStatuses.ByName("Running"),
            context.StartTime);

        return (state, result);
    }

    private async Task<List<IOrchestrationStepResult>?> ExecuteStepsInOrder(
        List<IOrchestrationStep> executionOrder,
        ExecutionState state,
        IOrchestrationContext context,
        OrchestrationResult result,
        CancellationToken cancellationToken)
    {
        var stepResults = new List<IOrchestrationStepResult>();

        foreach (var step in executionOrder)
        {
            if (ShouldCancelExecution(state, context, result, cancellationToken))
                return null;

            if (await WaitWhilePaused(state, result, cancellationToken).ConfigureAwait(false))
                return null;

            if (TrySkipStep(step, stepResults, result, context))
                continue;

            UpdateExecutionState(state, context, step, executionOrder.Count, stepResults.Count);

            var errorHandling = step.ErrorHandling is { } stepHandling ? stepHandling : context.Policy.DefaultErrorHandling ?? DefaultErrorHandling;
            var stepResult = await ExecuteStepWithErrorHandling(
                step, context, errorHandling, cancellationToken).ConfigureAwait(false);

            stepResults.Add(stepResult);
            result.AddStepResult(stepResult);

            if (context is OrchestrationExecutionContext ctx)
                ctx.RecordStepResult(step.StepId, stepResult);

            if (HandleStepFailure(stepResult, errorHandling, context, result, step))
                return null;
        }

        return stepResults;
    }

    private bool ShouldCancelExecution(
        ExecutionState state,
        IOrchestrationContext context,
        OrchestrationResult result,
        CancellationToken cancellationToken)
    {
        if (!cancellationToken.IsCancellationRequested && !state.IsCancellationRequested)
            return false;

        OrchestrationLogger<OrchestrationExecutor>.OrchestrationCancelled(_logger, context.ExecutionId.ToString(), result.OrchestrationId);
        result.Complete(ExecutionStatuses.ByName("Cancelled"), "Execution was cancelled");
        return true;
    }

    private static async Task<bool> WaitWhilePaused(
        ExecutionState state,
        OrchestrationResult result,
        CancellationToken cancellationToken)
    {
        while (state.IsPaused)
        {
            await Task.Delay(100, cancellationToken).ConfigureAwait(false);

            if (!cancellationToken.IsCancellationRequested && !state.IsCancellationRequested)
                continue;

            result.Complete(
                ExecutionStatuses.ByName("Cancelled"),
                "Execution was cancelled while paused");
            return true;
        }

        return false;
    }

    private bool TrySkipStep(
        IOrchestrationStep step,
        List<IOrchestrationStepResult> stepResults,
        OrchestrationResult result,
        IOrchestrationContext context)
    {
        if (!step.IsEnabled)
        {
            AddSkippedResult(step, stepResults, result, context, "Step is disabled");
            return true;
        }

        if (!AreDependenciesSatisfied(step, stepResults))
        {
            AddSkippedResult(step, stepResults, result, context, "One or more dependencies failed");
            return true;
        }

        return false;
    }

    private void AddSkippedResult(
        IOrchestrationStep step,
        List<IOrchestrationStepResult> stepResults,
        OrchestrationResult result,
        IOrchestrationContext context,
        string reason)
    {
        var skippedResult = OrchestrationStepResult.Skipped(step.StepId, step.Name, reason);
        stepResults.Add(skippedResult);
        result.AddStepResult(skippedResult);
        OrchestrationLogger<OrchestrationExecutor>.StepSkipped(_logger, context.ExecutionId.ToString(), step.StepId, reason);
    }

    private static void UpdateExecutionState(
        ExecutionState state,
        IOrchestrationContext context,
        IOrchestrationStep step,
        int totalSteps,
        int completedSteps)
    {
        if (context is OrchestrationExecutionContext execContext)
            execContext.SetCurrentStep(step);

        state.CurrentStepId = step.StepId;
        state.TotalSteps = totalSteps;
        state.CompletedSteps = completedSteps;
    }

    private bool HandleStepFailure(
        IOrchestrationStepResult stepResult,
        IErrorHandlingMode errorHandling,
        IOrchestrationContext context,
        OrchestrationResult result,
        IOrchestrationStep step)
    {
        if (!stepResult.Status.IsFailure || errorHandling.ContinuesExecution)
            return false;

        OrchestrationLogger<OrchestrationExecutor>.OrchestrationFailed(
            _logger,
            stepResult.Exception,
            context.ExecutionId.ToString(),
            result.OrchestrationId,
            step.StepId,
            // Why UnstatedFailure: a failed step result always carries its message (OrchestrationStepResult.Failure takes one), so one without
            // it is the producer's defect, named as such instead of given a default message (FDW-3580).
            stepResult.ErrorMessage is { } reason ? reason : UnstatedFailure.Message().Message);

        result.Complete(
            ExecutionStatuses.ByName("Failed"),
            stepResult.ErrorMessage,
            stepResult.Exception);

        return true;
    }

    private void CompleteFinalResult(
        OrchestrationResult result,
        List<IOrchestrationStepResult> stepResults,
        IOrchestrationContext context)
    {
        var finalStatus = stepResults.Any(r => r.Status.HasWarnings || r.Status.IsFailure)
            ? ExecutionStatuses.ByName("SucceededWithWarnings")
            : ExecutionStatuses.ByName("Succeeded");

        var lastOutput = stepResults
            .LastOrDefault(r => r.Status.IsSuccess)?.Output;

        result.Output = lastOutput;
        result.Complete(finalStatus);

        OrchestrationLogger<OrchestrationExecutor>.OrchestrationCompleted(
            _logger,
            context.ExecutionId.ToString(),
            finalStatus.Name,
            result.Duration,
            stepResults.Count);
    }

    /// <summary>
    /// Resolves the execution order of steps using topological sort.
    /// </summary>
    private static List<IOrchestrationStep> ResolveExecutionOrder(IOrchestration orchestration)
    {
        var steps = orchestration.Phases.ToDictionary(s => s.StepId, StringComparer.Ordinal);
        var inDegree = new Dictionary<string, int>(StringComparer.Ordinal);
        var adjacency = new Dictionary<string, List<string>>(StringComparer.Ordinal);

        // Initialize
        foreach (var step in orchestration.Phases)
        {
            inDegree[step.StepId] = 0;
            adjacency[step.StepId] = [];
        }

        // Build graph
        foreach (var step in orchestration.Phases)
        {
            foreach (var dependency in step.DependsOn)
            {
                if (adjacency.TryGetValue(dependency, out var dependents))
                {
                    dependents.Add(step.StepId);
                    inDegree[step.StepId]++;
                }
            }
        }

        // Kahn's algorithm
        var queue = new Queue<string>();
        foreach (var kvp in inDegree.Where(x => x.Value == 0))
        {
            queue.Enqueue(kvp.Key);
        }

        var result = new List<IOrchestrationStep>();

        while (queue.Count > 0)
        {
            var stepId = queue.Dequeue();
            result.Add(steps[stepId]);

            foreach (var dependent in adjacency[stepId])
            {
                inDegree[dependent]--;
                if (inDegree[dependent] == 0)
                {
                    queue.Enqueue(dependent);
                }
            }
        }

        // Check for cycles
        if (result.Count != orchestration.Phases.Count)
        {
            throw new InvalidOperationException(
                "Circular dependency detected in orchestration steps");
        }

        // Secondary sort by sequence number for steps at the same level
        return result
            .OrderBy(s => result.IndexOf(s))
            .ThenBy(s => s.SequenceNumber)
            .ToList();
    }

    /// <summary>
    /// Checks if all dependencies of a step have completed successfully.
    /// </summary>
    private static bool AreDependenciesSatisfied(
        IOrchestrationStep step,
        IReadOnlyCollection<IOrchestrationStepResult> completedResults)
    {
        if (step.DependsOn.Count == 0)
        {
            return true;
        }

        var completedSteps = completedResults.ToDictionary(r => r.StepId, StringComparer.Ordinal);

        return step.DependsOn.All(depId =>
            completedSteps.TryGetValue(depId, out var depResult) && depResult.Status.IsSuccess);
    }

    /// <summary>
    /// Executes a step with error handling and resilience.
    /// </summary>
    private async Task<IOrchestrationStepResult> ExecuteStepWithErrorHandling(
        IOrchestrationStep step,
        IOrchestrationContext context,
        IErrorHandlingMode errorHandling,
        CancellationToken cancellationToken)
    {
        var startTime = DateTimeOffset.UtcNow;

        OrchestrationLogger<OrchestrationExecutor>.StepStarted(_logger, context.ExecutionId.ToString(), step.StepId, step.Name, 1);

        try
        {
            return await DispatchStepExecution(step, context, errorHandling, startTime, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException ex)
        {
            return OrchestrationStepResult.Failure(
                step.StepId, step.Name, startTime, "Step was cancelled", ex, retryAttempts: 0);
        }
        catch (TimeoutException ex)
        {
            return OrchestrationStepResult.Failure(
                step.StepId, step.Name, startTime,
                step.Timeout is { } timeout
                    ? $"Step timed out after {timeout.TotalSeconds:F1} seconds"
                    : "Step timed out",
                ex, retryAttempts: 0);
        }
        catch (Exception ex)
        {
            return HandleStepException(step, context, startTime, ex);
        }
    }

    private async Task<IOrchestrationStepResult> DispatchStepExecution(
        IOrchestrationStep step,
        IOrchestrationContext context,
        IErrorHandlingMode errorHandling,
        DateTimeOffset startTime,
        CancellationToken cancellationToken)
    {
        var stepContext = new OrchestrationStepExecutionContext(
            $"{context.ExecutionId:N}-{step.StepId}",
            step,
            context,
            1);

        var cachedResult = await TryGetCachedStepResult(step, context, stepContext, cancellationToken)
            .ConfigureAwait(false);
        if (cachedResult != null)
            return cachedResult;

        // A step that retries states how many times; one that does not is refused, never given a count (FDW-3931).
        if (BuildResilienceOptions(step, errorHandling) is not { } resilienceOptions)
        {
            return OrchestrationStepResult.Failure(
                step.StepId, step.Name, startTime,
                OrchestrationLogger<OrchestrationExecutor>.StepRetryCountNotStated(_logger, context.ExecutionId.ToString(), step.StepId).Message);
        }

        if (resilienceOptions.MaxRetryAttempts > 0)
        {
            return await ExecuteWithResilience(
                step, context, stepContext, errorHandling, resilienceOptions,
                startTime, cancellationToken).ConfigureAwait(false);
        }

        return await ExecuteWithoutResilience(
            step, context, stepContext, errorHandling,
            startTime, cancellationToken).ConfigureAwait(false);
    }

    private OrchestrationStepResult HandleStepException(
        IOrchestrationStep step,
        IOrchestrationContext context,
        DateTimeOffset startTime,
        Exception ex)
    {
        OrchestrationLogger<OrchestrationExecutor>.StepFailed(
            _logger, ex, context.ExecutionId.ToString(), step.StepId, 1, ex.Message);

        return OrchestrationStepResult.Failure(
            step.StepId, step.Name, startTime, ex.Message, ex, 0);
    }

    private async Task<IOrchestrationStepResult?> TryGetCachedStepResult(
        IOrchestrationStep step,
        IOrchestrationContext context,
        OrchestrationStepExecutionContext stepContext,
        CancellationToken cancellationToken)
    {
        if (!step.IsCacheable || _cache == null)
            return null;

        var key = OrchestrationStepCacheKey.Build(context, step.StepId, stepContext.InputData, _logger);
        if (!key.HasSucceeded(out var keyValue) || keyValue is not { } cacheKey)
        {
            // The step runs without the cache; Build has logged the reason.
            key.LogAndEnd(reason => reason);
            return null;
        }

        var cachedResult = await _cache.Get<IOrchestrationStepResult>(cacheKey, cancellationToken)
            .ConfigureAwait(false);

        if (cachedResult != null)
        {
            OrchestrationLogger<OrchestrationExecutor>.CacheHit(_logger, cacheKey, "StepResult");
            return new OrchestrationStepResult(
                step.StepId,
                step.Name,
                cachedResult.Status,
                cachedResult.StartTime,
                cachedResult.EndTime)
            {
                Output = cachedResult.Output,
                RecordsProcessed = cachedResult.RecordsProcessed,
                WasCached = true
            };
        }

        return null;
    }

    private async Task<IOrchestrationStepResult> ExecuteWithResilience(
        IOrchestrationStep step,
        IOrchestrationContext context,
        OrchestrationStepExecutionContext stepContext,
        IErrorHandlingMode errorHandling,
        ResilienceOptions resilienceOptions,
        DateTimeOffset startTime,
        CancellationToken cancellationToken)
    {
        var pipeline = _resilienceFactory.Create<object?>(resilienceOptions);
        var retryAttempts = 0;

        try
        {
            var output = await pipeline.ExecuteAsync(async ct =>
            {
                retryAttempts = stepContext.AttemptNumber - 1;
                var stepOutput = await ExecuteStepCore(step, stepContext, ct).ConfigureAwait(false);
                stepContext.IncrementAttempt();
                return stepOutput;
            }, cancellationToken).ConfigureAwait(false);

            var result = OrchestrationStepResult.Success(
                step.StepId, step.Name, startTime, output, retryAttempts: retryAttempts);

            await CacheStepResultIfApplicable(step, context, stepContext, result, cancellationToken)
                .ConfigureAwait(false);

            return result;
        }
        catch (Exception ex)
        {
            retryAttempts = stepContext.AttemptNumber - 1;
            return await HandleErrorHandlingDispatch(
                step, context, stepContext, errorHandling, startTime, ex, retryAttempts, cancellationToken)
                .ConfigureAwait(false);
        }
    }

    private async Task<IOrchestrationStepResult> ExecuteWithoutResilience(
        IOrchestrationStep step,
        IOrchestrationContext context,
        OrchestrationStepExecutionContext stepContext,
        IErrorHandlingMode errorHandling,
        DateTimeOffset startTime,
        CancellationToken cancellationToken)
    {
        try
        {
            var output = await ExecuteStepCore(step, stepContext, cancellationToken).ConfigureAwait(false);

            var result = OrchestrationStepResult.Success(
                step.StepId, step.Name, startTime, output);

            await CacheStepResultIfApplicable(step, context, stepContext, result, cancellationToken)
                .ConfigureAwait(false);

            return result;
        }
        catch (Exception ex)
        {
            return await HandleErrorHandlingDispatch(
                step, context, stepContext, errorHandling, startTime, ex, 0, cancellationToken)
                .ConfigureAwait(false);
        }
    }

    private async Task<IOrchestrationStepResult> HandleErrorHandlingDispatch(
        IOrchestrationStep step,
        IOrchestrationContext context,
        OrchestrationStepExecutionContext stepContext,
        IErrorHandlingMode errorHandling,
        DateTimeOffset startTime,
        Exception ex,
        int retryAttempts,
        CancellationToken cancellationToken)
    {
        OrchestrationLogger<OrchestrationExecutor>.StepFailed(
            _logger, ex, context.ExecutionId.ToString(), step.StepId, retryAttempts + 1, ex.Message);

        var errorResult = await errorHandling.HandleError(ex, stepContext, cancellationToken)
            .ConfigureAwait(false);

        if (errorHandling.ContinuesExecution)
        {
            return OrchestrationStepResult.SuccessWithWarnings(
                step.StepId, step.Name, startTime,
                $"Step failed but execution continues: {ex.Message}",
                retryAttempts: retryAttempts);
        }

        // The error handler's own failure or cancel, when it did not succeed, is why the step failed; otherwise the exception is.
        if (!errorResult.IsSuccess)
        {
            return OrchestrationStepResult.Failure(step.StepId, step.Name, startTime, errorResult, ex, retryAttempts);
        }

        return OrchestrationStepResult.Failure(step.StepId, step.Name, startTime, ex.Message, ex, retryAttempts);
    }

    /// <summary>
    /// Core step execution - to be overridden by derived classes or step executors.
    /// </summary>
    /// <exception cref="InvalidOperationException">No step executor is registered and no derived class runs the step.</exception>
    protected virtual Task<object?> ExecuteStepCore(
        IOrchestrationStep step,
        OrchestrationStepExecutionContext context,
        CancellationToken cancellationToken)
    {
        // Default implementation - derived classes or step executors should provide actual logic
        // For now, we'll look for a registered step executor
        var executorType = typeof(IOrchestrationStepExecutor);
        var executor = context.OrchestrationContext.Services.GetService(executorType) as IOrchestrationStepExecutor;

        if (executor != null)
        {
            return ExecuteWithStepExecutor(executor, step, context, cancellationToken);
        }

        // Without an executor the step cannot run, so it fails: a null output would be recorded as a success for work nothing did.
        throw new InvalidOperationException(OrchestrationLogger<OrchestrationExecutor>.NoStepExecutorFound(
            _logger,
            context.OrchestrationContext.ExecutionId.ToString(),
            step.StepId).Message);
    }

    private static async Task<object?> ExecuteWithStepExecutor(
        IOrchestrationStepExecutor executor,
        IOrchestrationStep step,
        OrchestrationStepExecutionContext context,
        CancellationToken cancellationToken)
    {
        var input = context.InputData.TryGetValue("previousOutput", out var prevOutput) ? prevOutput : null;

        var result = await executor.Execute(step, context.OrchestrationContext, input, cancellationToken)
            .ConfigureAwait(false);

        if (!result.HasSucceeded(out var resultValue))
        {
            // A cancelled step is thrown as a cancel, which the step's handling takes as one (FDW-6065); only a failure is thrown as the step's failure.
            if (result.IsCancelled)
            {
                throw new OperationCanceledException(result.CurrentMessage, cancellationToken);
            }

            throw new UnsuccessfulResultException(result.PassUp());
        }

        return resultValue?.Output;
    }

    /// <summary>
    /// Builds resilience options from step configuration; null when the step retries and its configuration states no retry count.
    /// </summary>
    private static ResilienceOptions? BuildResilienceOptions(
        IOrchestrationStep step,
        IErrorHandlingMode errorHandling)
    {
        var options = new ResilienceOptions
        {
            Timeout = step.Timeout,
            ErrorHandlingMode = errorHandling
        };

        if (errorHandling.SupportsRetry)
        {
            if (step.Configuration is not OrchestrationStepConfiguration stated)
            {
                return null;
            }

            options.MaxRetryAttempts = stated.MaxRetries;

            // Use exponential backoff by default for retry modes
            options.BackoffStrategy = BackoffStrategies.ByName("Exponential");
        }
        else
        {
            options.MaxRetryAttempts = 0;
        }

        return options;
    }

    /// <summary>
    /// Caches the step result if the step is cacheable.
    /// </summary>
    private async Task CacheStepResultIfApplicable(
        IOrchestrationStep step,
        IOrchestrationContext context,
        OrchestrationStepExecutionContext stepContext,
        OrchestrationStepResult result,
        CancellationToken cancellationToken)
    {
        if (!step.IsCacheable || _cache == null || !result.Status.IsSuccess)
        {
            return;
        }

        var key = OrchestrationStepCacheKey.Build(context, step.StepId, stepContext.InputData, _logger);
        if (!key.HasSucceeded(out var keyValue) || keyValue is not { } cacheKey)
        {
            // The step has its result, which is not cached; Build has logged the reason.
            key.LogAndEnd(reason => reason);
            return;
        }

        var cacheDuration = context.Policy.ResultCacheDuration ?? DefaultResultCacheDuration;

        await _cache.Set(
            cacheKey,
            result,
            CacheEntryOptions.AbsoluteExpiring(cacheDuration),
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Pauses execution of an orchestration.
    /// </summary>
    /// <param name="executionId">The execution ID to pause.</param>
    /// <returns>Result indicating success or failure.</returns>
    [ReturnsResultCodes(31000)]
    public Result Pause(string executionId)
    {
        if (_activeExecutions.TryGetValue(executionId, out var state))
        {
            state.IsPaused = true;
            return Result.Succeeded(OrchestrationLogger<OrchestrationExecutor>.OrchestrationPaused(
                _logger,
                executionId,
                state.OrchestrationId,
                state.CurrentStepId));
        }

        return Failure.From(OrchestrationLogger<OrchestrationExecutor>.ExecutionNotFound(_logger, executionId));
    }

    /// <summary>
    /// Resumes a paused execution.
    /// </summary>
    /// <param name="executionId">The execution ID to resume.</param>
    /// <returns>Result indicating success or failure.</returns>
    [ReturnsResultCodes(31000)]
    public Result Resume(string executionId)
    {
        if (_activeExecutions.TryGetValue(executionId, out var state))
        {
            state.IsPaused = false;
            return Result.Succeeded(OrchestrationLogger<OrchestrationExecutor>.OrchestrationResumed(
                _logger,
                executionId,
                state.OrchestrationId,
                state.CurrentStepId));
        }

        return Failure.From(OrchestrationLogger<OrchestrationExecutor>.ExecutionNotFound(_logger, executionId));
    }

    /// <summary>
    /// Cancels execution of an orchestration.
    /// </summary>
    /// <param name="executionId">The execution ID to cancel.</param>
    /// <returns>Result indicating success or failure.</returns>
    [ReturnsResultCodes(31000)]
    public Result Cancel(string executionId)
    {
        if (_activeExecutions.TryGetValue(executionId, out var state))
        {
            state.IsCancellationRequested = true;
            return Result.Succeeded(OrchestrationLogger<OrchestrationExecutor>.CancellationRequested(
                _logger,
                executionId,
                state.OrchestrationId));
        }

        return Failure.From(OrchestrationLogger<OrchestrationExecutor>.ExecutionNotFound(_logger, executionId));
    }

    /// <summary>
    /// Gets the status of an execution.
    /// </summary>
    /// <param name="executionId">The execution ID.</param>
    /// <returns>The execution status, or null if not found.</returns>
    public ExecutionState? GetStatus(string executionId)
    {
        return _activeExecutions.TryGetValue(executionId, out var state) ? state : null;
    }

    /// <summary>
    /// Tracks the state of an active execution.
    /// </summary>
    public sealed class ExecutionState
    {
        /// <summary>
        /// Gets the execution ID.
        /// </summary>
        public string ExecutionId { get; }

        /// <summary>
        /// Gets the orchestration ID.
        /// </summary>
        public string OrchestrationId { get; }

        /// <summary>
        /// Gets or sets whether execution is paused.
        /// </summary>
        public bool IsPaused { get; set; }

        /// <summary>
        /// Gets or sets whether cancellation has been requested.
        /// </summary>
        public bool IsCancellationRequested { get; set; }

        /// <summary>
        /// Gets or sets the current step being executed.
        /// </summary>
        public string? CurrentStepId { get; set; }

        /// <summary>
        /// Gets or sets the total number of steps.
        /// </summary>
        public int TotalSteps { get; set; }

        /// <summary>
        /// Gets or sets the number of completed steps.
        /// </summary>
        public int CompletedSteps { get; set; }

        /// <summary>
        /// Gets the percent complete.
        /// </summary>
        public double PercentComplete => TotalSteps > 0 ? (double)CompletedSteps / TotalSteps * 100 : 0;

        /// <summary>
        /// Initializes a new instance of the <see cref="ExecutionState"/> class.
        /// </summary>
        public ExecutionState(string executionId, string orchestrationId)
        {
            ExecutionId = executionId;
            OrchestrationId = orchestrationId;
        }
    }
}
