using System;
using System.Linq;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Abstractions.Results;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Evaluations.HclLcl;

/// <summary>
/// The checks the HCL-LCL type and its factory share (FDW-9501): a fact a subject reports as a number, a limit source that is an option, and members that fit it. The type's
/// Check runs them when an evaluation is saved, CheckAttach when it is attached, and the factory again when it builds an evaluator from a stored row.
/// </summary>
internal static class HclLclChecks
{
    /// <summary>The fact a subject reports, when its kind is a number.</summary>
    /// <param name="subject">The subject.</param>
    /// <param name="fact">The fact's name.</param>
    /// <returns>The fact; none when the subject reports no number of that name.</returns>
    public static EvaluationField? NumberFact(IEvaluationSubjectType subject, string fact)
        => subject.Facts.FirstOrDefault(field => field.Kind.IsNumber && string.Equals(field.Name, fact, StringComparison.Ordinal));

    /// <summary>The refusal of a fact that is not reported as a number (<c>EvaluationFactNotReported</c>, OPS-20022).</summary>
    /// <param name="evaluation">The evaluation's name.</param>
    /// <param name="fact">The fact.</param>
    /// <param name="where">What does not report it, as the refusal says it.</param>
    /// <param name="logger">The logger the refusal writes its line to.</param>
    /// <returns>The refusal.</returns>
    [ReturnsResultCodes(20022)]
    public static Result FactNotReported(string evaluation, string fact, string where, ILogger logger)
        => Failure.From(OperationsResultCodes.ByName("EvaluationFactNotReported"), logger, ResultDetails.Create("Evaluation", evaluation).With("Fact", fact).With("Where", where));

    /// <summary>The limit source an evaluation states.</summary>
    /// <param name="configuration">The evaluation's configuration.</param>
    /// <param name="logger">The logger a refusal writes its line to.</param>
    /// <returns>The source; <c>EvaluationConfigurationInvalid</c> when it is not an option of <see cref="ControlLimitSources"/>.</returns>
    [ReturnsResultCodes(20020)]
    public static Result<IControlLimitSource> Source(HclLclEvaluationConfiguration configuration, ILogger logger)
        => ControlLimitSources.All().FirstOrDefault(source => string.Equals(source.Name, configuration.LimitSource, StringComparison.Ordinal)) is { } source
            ? Result<IControlLimitSource>.Succeeded(source)
            : Failure.From(
                OperationsResultCodes.ByName("EvaluationConfigurationInvalid"),
                logger,
                ResultDetails.Create("Evaluation", configuration.Name).With("EvaluationType", "HclLcl").With("Member", nameof(HclLclEvaluationConfiguration.LimitSource))
                    .With("Reason", $"is '{configuration.LimitSource}', which is not one of {string.Join(", ", ControlLimitSources.All().Select(option => option.Name))}"));

    /// <summary>Whether an evaluation's members fit its limit source.</summary>
    /// <param name="configuration">The evaluation's configuration.</param>
    /// <param name="source">Its limit source.</param>
    /// <param name="keptSamples">How many samples the host keeps of a fact on a subject.</param>
    /// <param name="logger">The logger a refusal writes its line to.</param>
    /// <returns>Success; or <c>ControlLimitsInvalid</c> (OPS-20027) with every fault in its reason.</returns>
    [ReturnsResultCodes(20027)]
    public static Result Fits(HclLclEvaluationConfiguration configuration, IControlLimitSource source, int keptSamples, ILogger logger)
        => source.Faults(configuration, keptSamples) is { Count: > 0 } faults
            ? Failure.From(
                OperationsResultCodes.ByName("ControlLimitsInvalid"),
                logger,
                ResultDetails.Create("Evaluation", configuration.Name).With("LimitSource", source.Name).With("Reason", string.Join("; ", faults)))
            : Result.Succeeded();

    /// <summary>Whether an evaluation's source is an option and its members fit it.</summary>
    /// <param name="configuration">The evaluation's configuration.</param>
    /// <param name="keptSamples">How many samples the host keeps of a fact on a subject.</param>
    /// <param name="logger">The logger a refusal writes its line to.</param>
    /// <returns>The source; the refusal of <see cref="Source"/> or <see cref="Fits"/>.</returns>
    [ReturnsResultCodes(20020, 20027, 91010)]
    public static Result<IControlLimitSource> Limits(HclLclEvaluationConfiguration configuration, int keptSamples, ILogger logger)
    {
        var source = Source(configuration, logger);
        if (!source.HasSucceeded(out var sourceValue) || sourceValue is not { } found)
        {
            return source;
        }

        var fits = Fits(configuration, found, keptSamples, logger);
        return !fits.IsSuccess ? fits.PassUp<IControlLimitSource>() : source;
    }
}
