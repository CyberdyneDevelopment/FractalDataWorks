using System;
using System.Linq;
using Fdw.Operations.Abstractions.Results;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Evaluations.Dates;

/// <summary>
/// The checks the Date and DateWindow types and their factories share (FDW-9500): a time zone the server knows, a window kind that is an option, and a window that states
/// what its kind states. The type's Check runs them when an evaluation is saved, and the factory again when it builds an evaluator from a stored row.
/// </summary>
internal static class DateEvaluationChecks
{
    /// <summary>The time zone an evaluation states, as the server knows it.</summary>
    /// <param name="evaluation">The evaluation's name.</param>
    /// <param name="timeZone">The zone's id.</param>
    /// <param name="logger">The logger a refusal writes its line to.</param>
    /// <returns>The zone; <c>TimeZoneUnknown</c> (OPS-20025) when the server knows none of that id.</returns>
    public static IGenericResult<TimeZoneInfo> Zone(string evaluation, string timeZone, ILogger logger)
        => TimeZoneInfo.TryFindSystemTimeZoneById(timeZone, out var zone)
            ? GenericResult<TimeZoneInfo>.Success(zone)
            : GenericResult<TimeZoneInfo>.Failure(OperationsResultCodes.ByName("TimeZoneUnknown"), logger, ResultDetails.Create("Evaluation", evaluation).With("TimeZone", timeZone));

    /// <summary>The kind of window an evaluation states.</summary>
    /// <param name="window">The evaluation's configuration.</param>
    /// <param name="logger">The logger a refusal writes its line to.</param>
    /// <returns>The kind; <c>EvaluationConfigurationInvalid</c> when it is not an option of <see cref="DateWindowKinds"/>.</returns>
    public static IGenericResult<IDateWindowKind> Kind(DateWindowEvaluationConfiguration window, ILogger logger)
        => DateWindowKinds.All().FirstOrDefault(kind => string.Equals(kind.Name, window.WindowKind, StringComparison.Ordinal)) is { } kind
            ? GenericResult<IDateWindowKind>.Success(kind)
            : GenericResult<IDateWindowKind>.Failure(
                OperationsResultCodes.ByName("EvaluationConfigurationInvalid"),
                logger,
                ResultDetails.Create("Evaluation", window.Name).With("EvaluationType", "DateWindow").With("Member", nameof(DateWindowEvaluationConfiguration.WindowKind))
                    .With("Reason", $"is '{window.WindowKind}', which is not one of {string.Join(", ", DateWindowKinds.All().Select(option => option.Name))}"));

    /// <summary>Whether a window states what its kind states and nothing else.</summary>
    /// <param name="window">The evaluation's configuration.</param>
    /// <param name="kind">Its kind.</param>
    /// <param name="logger">The logger a refusal writes its line to.</param>
    /// <returns>Success; or <c>DateWindowInvalid</c> (OPS-20026) with every fault in its reason.</returns>
    public static IGenericResult Shape(DateWindowEvaluationConfiguration window, IDateWindowKind kind, ILogger logger)
        => kind.Faults(window) is { Count: > 0 } faults
            ? GenericResult.Failure(OperationsResultCodes.ByName("DateWindowInvalid"), logger, ResultDetails.Create("Evaluation", window.Name).With("Reason", string.Join("; ", faults)))
            : GenericResult.Success();
}
