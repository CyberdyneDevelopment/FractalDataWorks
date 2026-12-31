using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Results;
using Fdw.Operations.Evaluations.Dates;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Evaluations.ExecutionMonitor;

/// <summary>
/// The checks the ExecutionMonitor type and its factory share (FDW-9502): an expectation source that is an option, members that fit it, and a window that is a DateWindow
/// evaluation. The type's Check runs them when an evaluation is saved, and the factory and evaluator again on a stored row.
/// </summary>
internal static class ExecutionMonitorChecks
{
    /// <summary>The expectation source an evaluation states.</summary>
    /// <param name="configuration">The evaluation's configuration.</param>
    /// <param name="logger">The logger a refusal writes its line to.</param>
    /// <returns>The source; <c>EvaluationConfigurationInvalid</c> when it is not an option of <see cref="ExpectationSources"/>.</returns>
    [ReturnsResultCodes(20020)]
    public static Result<IExpectationSource> Source(ExecutionMonitorEvaluationConfiguration configuration, ILogger logger)
        => ExpectationSources.All().FirstOrDefault(source => string.Equals(source.Name, configuration.ExpectationSource, StringComparison.Ordinal)) is { } source
            ? Result<IExpectationSource>.Succeeded(source)
            : Failure.From(
                OperationsResultCodes.ByName("EvaluationConfigurationInvalid"),
                logger,
                ResultDetails.Create("Evaluation", configuration.Name).With("EvaluationType", "ExecutionMonitor").With("Member", nameof(ExecutionMonitorEvaluationConfiguration.ExpectationSource))
                    .With("Reason", $"is '{configuration.ExpectationSource}', which is not one of {string.Join(", ", ExpectationSources.All().Select(option => option.Name))}"));

    /// <summary>Whether an evaluation's members fit its expectation source.</summary>
    /// <param name="configuration">The evaluation's configuration.</param>
    /// <param name="source">Its expectation source.</param>
    /// <param name="logger">The logger a refusal writes its line to.</param>
    /// <returns>Success; or <c>ExpectationInvalid</c> (OPS-20028) with every fault in its reason.</returns>
    [ReturnsResultCodes(20028)]
    public static Result Fits(ExecutionMonitorEvaluationConfiguration configuration, IExpectationSource source, ILogger logger)
    {
        var faults = new List<string>(source.Faults(configuration));
        if (configuration.StartWithinSeconds is <= 0)
        {
            faults.Add("StartWithinSeconds is above zero");
        }

        return faults.Count > 0
            ? Failure.From(
                OperationsResultCodes.ByName("ExpectationInvalid"),
                logger,
                ResultDetails.Create("Evaluation", configuration.Name).With("ExpectationSource", source.Name).With("Reason", string.Join("; ", faults)))
            : Result.Succeeded();
    }

    /// <summary>Whether an evaluation's source is an option and its members fit it.</summary>
    /// <param name="configuration">The evaluation's configuration.</param>
    /// <param name="logger">The logger a refusal writes its line to.</param>
    /// <returns>The source; the refusal of <see cref="Source"/> or <see cref="Fits"/>.</returns>
    [ReturnsResultCodes(20020, 20028, 91010)]
    public static Result<IExpectationSource> Expectation(ExecutionMonitorEvaluationConfiguration configuration, ILogger logger)
    {
        var source = Source(configuration, logger);
        if (!source.HasSucceeded(out var sourceValue) || sourceValue is not { } found)
        {
            return source;
        }

        var fits = Fits(configuration, found, logger);
        return !fits.IsSuccess ? fits.PassUp<IExpectationSource>() : source;
    }

    /// <summary>The DateWindow evaluation an evaluation's window refers to, read and found well formed.</summary>
    /// <param name="configuration">The evaluation's configuration, which states a WindowEvaluationId.</param>
    /// <param name="windowId">The Id it states.</param>
    /// <param name="evaluations">Reads the evaluation the window refers to.</param>
    /// <param name="logger">The logger a refusal writes its line to.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>
    /// The window; <c>WindowEvaluationNotFound</c> (OPS-31011) when no evaluation has the Id, <c>WindowEvaluationNotDateWindow</c> (OPS-20029) when it is of another type,
    /// or the DateWindow refusal of a window that is not well formed.
    /// </returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<ExecutionMonitorWindow>> Window(
        ExecutionMonitorEvaluationConfiguration configuration, Guid windowId, IEvaluationConfigurationProvider evaluations, ILogger logger, CancellationToken cancellationToken)
    {
        var read = (await evaluations.Get(windowId, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false)).WhenAbsent(() => Failure.From(
            OperationsResultCodes.ByName("WindowEvaluationNotFound"), logger,
            ResultDetails.Create("Evaluation", configuration.Name).With("WindowEvaluationId", windowId.ToString("D"))));
        if (!read.HasSucceeded(out var readValue) || readValue is null)
        {
            return read.PassUp<ExecutionMonitorWindow>();
        }

        if (readValue is not DateWindowEvaluationConfiguration window)
        {
            return Failure.From(
                OperationsResultCodes.ByName("WindowEvaluationNotDateWindow"), logger,
                ResultDetails.Create("Evaluation", configuration.Name).With("Window", readValue.Name).With("WindowType", readValue.Implementation));
        }

        var zone = DateEvaluationChecks.Zone(window.Name, window.TimeZone, logger);
        if (!zone.HasSucceeded(out var zoneValue) || zoneValue is not { } found)
        {
            return zone.PassUp<ExecutionMonitorWindow>();
        }

        var kind = DateEvaluationChecks.Kind(window, logger);
        if (!kind.HasSucceeded(out var kindValue) || kindValue is not { } shape)
        {
            return kind.PassUp<ExecutionMonitorWindow>();
        }

        var checkedShape = DateEvaluationChecks.Shape(window, shape, logger);
        return checkedShape.IsSuccess ? Result<ExecutionMonitorWindow>.Succeeded(new ExecutionMonitorWindow(window, found, shape)) : checkedShape.PassUp<ExecutionMonitorWindow>();
    }
}
