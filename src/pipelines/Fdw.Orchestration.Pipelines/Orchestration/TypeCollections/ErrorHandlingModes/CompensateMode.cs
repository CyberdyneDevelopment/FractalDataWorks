using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Orchestration.Abstractions;
using Fdw.Orchestration.Abstractions.TypeCollections.ErrorHandlingModeOptions;
using Fdw.Results;
using Fdw.Orchestration.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using ErrorHandlingModesCollection = Fdw.Orchestration.Abstractions.TypeCollections.ErrorHandlingModeOptions.ErrorHandlingModes;

namespace Fdw.Orchestration.TypeCollections.ErrorHandlingModes;

/// <summary>
/// Error handling mode that triggers compensation logic (saga pattern).
/// </summary>
/// <remarks>
/// Use this mode when failures require undoing previously completed operations.
/// When an error occurs, this mode stops execution and triggers compensation
/// for all completed steps/stages in reverse order.
/// Useful for distributed transactions and multi-step operations requiring atomicity.
/// </remarks>
[TypeOption(typeof(ErrorHandlingModesCollection), "Compensate")]
public sealed class CompensateMode : ErrorHandlingModeBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="CompensateMode"/> class.
    /// </summary>
    public CompensateMode()
        : base(
            name: "Compensate",
            continuesExecution: false,  // Stops to execute compensation
            supportsRetry: false,
            triggersCompensation: true)  // Unique to this mode
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodes(91004)]
    public override Task<Result> HandleError(
        Exception error,
        IOrchestrationStepExecutionContext context,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult<Result>(
            Failure.From(ErrorHandlingLogger<CompensateMode>.StepFailedTriggeringCompensation(
                NullLogger<CompensateMode>.Instance, context.StepId, error.Message)));
    }
}
