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
    public static IGenericResult<IExpectationSource> Source(ExecutionMonitorEvaluationConfiguration configuration, ILogger logger)
        => ExpectationSources.All().FirstOrDefault(source => string.Equals(source.Name, configuration.ExpectationSource, StringComparison.Ordinal)) is { } source
            ? GenericResult<IExpectationSource>.Success(source)
            : GenericResult<IExpectationSource>.Failure(
                OperationsResultCodes.ByName("EvaluationConfigurationInvalid"),
                logger,
                ResultDetails.Create("Evaluation", configuration.Name).With("EvaluationType", "ExecutionMonitor").With("Member", nameof(ExecutionMonitorEvaluationConfiguration.ExpectationSource))
                    .With("Reason", $"is '{configuration.ExpectationSource}', which is not one of {string.Join(", ", ExpectationSources.All().Select(option => option.Name))}"));

    /// <summary>Whether an evaluation's members fit its expectation source.</summary>
    /// <param name="configuration">The evaluation's configuration.</param>
    /// <param name="source">Its expectation source.</param>
    /// <param name="logger">The logger a refusal writes its line to.</param>
    /// <returns>Success; or <c>ExpectationInvalid</c> (OPS-20028) with every fault in its reason.</returns>
    public static IGenericResult Fits(ExecutionMonitorEvaluationConfiguration configuration, IExpectationSource source, ILogger logger)
    {
        var faults = new List<string>(source.Faults(configuration));
        if (configuration.StartWithinSeconds is <= 0)
        {
            faults.Add("StartWithinSeconds is above zero");
        }

        return faults.Count > 0
            ? GenericResult.Failure(
                OperationsResultCodes.ByName("ExpectationInvalid"),
                logger,
                ResultDetails.Create("Evaluation", configuration.Name).With("ExpectationSource", source.Name).With("Reason", string.Join("; ", faults)))
            : GenericResult.Success();
    }

    /// <summary>Whether an evaluation's source is an option and its members fit it.</summary>
    /// <param name="configuration">The evaluation's configuration.</param>
    /// <param name="logger">The logger a refusal writes its line to.</param>
    /// <returns>The source; the refusal of <see cref="Source"/> or <see cref="Fits"/>.</returns>
    public static IGenericResult<IExpectationSource> Expectation(ExecutionMonitorEvaluationConfiguration configuration, ILogger logger)
    {
        var source = Source(configuration, logger);
        if (source.IsFailure || source.Value is not { } found)
        {
            return source;
        }

        var fits = Fits(configuration, found, logger);
        return fits.IsFailure ? fits.ToNewResult<IExpectationSource>() : source;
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
    public static async Task<IGenericResult<ExecutionMonitorWindow>> Window(
        ExecutionMonitorEvaluationConfiguration configuration, Guid windowId, IEvaluationConfigurationProvider evaluations, ILogger logger, CancellationToken cancellationToken)
    {
        var read = await evaluations.Get(windowId, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure)
        {
            return read.ToNewResult<ExecutionMonitorWindow>();
        }

        if (read.Value is null)
        {
            return GenericResult<ExecutionMonitorWindow>.Failure(
                OperationsResultCodes.ByName("WindowEvaluationNotFound"), logger,
                ResultDetails.Create("Evaluation", configuration.Name).With("WindowEvaluationId", windowId.ToString("D")));
        }

        if (read.Value is not DateWindowEvaluationConfiguration window)
        {
            return GenericResult<ExecutionMonitorWindow>.Failure(
                OperationsResultCodes.ByName("WindowEvaluationNotDateWindow"), logger,
                ResultDetails.Create("Evaluation", configuration.Name).With("Window", read.Value.Name).With("WindowType", read.Value.Implementation));
        }

        var zone = DateEvaluationChecks.Zone(window.Name, window.TimeZone, logger);
        if (zone.IsFailure || zone.Value is not { } found)
        {
            return zone.ToNewResult<ExecutionMonitorWindow>();
        }

        var kind = DateEvaluationChecks.Kind(window, logger);
        if (kind.IsFailure || kind.Value is not { } shape)
        {
            return kind.ToNewResult<ExecutionMonitorWindow>();
        }

        var checkedShape = DateEvaluationChecks.Shape(window, shape, logger);
        return checkedShape.IsFailure ? checkedShape.ToNewResult<ExecutionMonitorWindow>() : GenericResult<ExecutionMonitorWindow>.Success(new ExecutionMonitorWindow(window, found, shape));
    }
}
