using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections;
using Fdw.Results;

namespace Fdw.Orchestration.Abstractions.TypeCollections.ErrorHandlingModeOptions;

/// <summary>
/// Base class for error handling mode TypeOptions.
/// </summary>
/// <remarks>
/// Provides common functionality for error handling modes used in orchestration steps.
/// Derived classes implement specific error handling behaviors.
/// </remarks>
public abstract class ErrorHandlingModeBase : TypeOptionBase<ErrorHandlingModeBase>, IErrorHandlingMode
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ErrorHandlingModeBase"/> class.
    /// </summary>
    /// <param name="name">Human-readable name.</param>
    /// <param name="continuesExecution">Whether execution continues after error.</param>
    /// <param name="supportsRetry">Whether this mode supports retry attempts.</param>
    /// <param name="triggersCompensation">Whether this mode triggers compensation logic.</param>
    protected ErrorHandlingModeBase(
        string name,
        bool continuesExecution,
        bool supportsRetry,
        bool triggersCompensation)
        : base(name, $"ErrorHandlingModes:{name}", name, $"{name} error handling", "Orchestration")
    {
        ContinuesExecution = continuesExecution;
        SupportsRetry = supportsRetry;
        TriggersCompensation = triggersCompensation;
    }

    /// <inheritdoc/>
    public bool ContinuesExecution { get; }

    /// <inheritdoc/>
    public bool SupportsRetry { get; }

    /// <inheritdoc/>
    public bool TriggersCompensation { get; }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public abstract Task<Result> HandleError(
        Exception error,
        IOrchestrationStepExecutionContext context,
        CancellationToken cancellationToken = default);
}
