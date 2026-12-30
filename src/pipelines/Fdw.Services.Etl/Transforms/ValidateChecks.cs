using System.Collections.Generic;
using System.Linq;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions;
using Fdw.Services.Etl.Abstractions.OptionTypes;
using Fdw.Services.Etl.Logging;
using Fdw.Services.Etl.Pipelines.Loads;
using Fdw.Services.Etl.Predicates;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Transforms;

/// <summary>
/// The checks of one Validate stage for one run: each condition read, in order, with the run's parameters placed in it.
/// </summary>
/// <remarks>
/// Why prepared once: a check that cannot be read, and a stage that does not say what a failing record causes, stop the
/// stage before it sees a record. There is no default action and no check is skipped.
/// </remarks>
internal sealed class ValidateChecks
{
    private const string Kind = "Validate";

    private readonly List<(string Name, IRecordPredicate Predicate)> _checks;

    private ValidateChecks(IValidateFailAction action, List<(string Name, IRecordPredicate Predicate)> checks)
    {
        FailAction = action;
        _checks = checks;
    }

    /// <summary>Gets what a failing record causes.</summary>
    public IValidateFailAction FailAction { get; }

    [ReturnsResultCodes(20101, 21000, 91010)]
    [ReturnsResultCodeRange(20205, 20207)]
    public static Result<ValidateChecks> Prepare(PipelineTransformConfiguration config, ITransformContext context)
    {
        if (string.IsNullOrWhiteSpace(config.OnFail))
        {
            return Failure.From(TransformLog<ValidateChecks>.TransformParamsInvalid(
                context.Logger.ForOwner<ValidateChecks>(), config.Name, Kind, "a validate states what a failing record causes (onFail)"));
        }

        var action = ValidateFailActions.ByName(config.OnFail);
        if (ReferenceEquals(action, ValidateFailActions.NotFound))
        {
            return Failure.From(TransformLog<ValidateChecks>.TransformParamsInvalid(
                context.Logger.ForOwner<ValidateChecks>(), config.Name, Kind, $"onFail '{config.OnFail}' is not a validate failing action"));
        }

        if (config.Checks.Count == 0)
        {
            return Failure.From(TransformLog<ValidateChecks>.TransformParamsInvalid(
                context.Logger.ForOwner<ValidateChecks>(), config.Name, Kind, "a validate names at least one check"));
        }

        var checks = new List<(string Name, IRecordPredicate Predicate)>();
        foreach (var check in config.Checks.OrderBy(c => c.Ordinal))
        {
            var read = Read(config, check, context);
            if (!read.HasSucceeded(out var readValue))
            {
                return read.PassUp<ValidateChecks>();
            }

            checks.Add((check.Name, readValue!));
        }

        return Result<ValidateChecks>.Succeeded(new ValidateChecks(action, checks));
    }

    /// <summary>
    /// Refuses a record a check cannot judge: the check would compare a date that has a time zone offset with one that has none.
    /// </summary>
    [ReturnsResultCodes(21005)]
    public Result Refusal(IDictionary<string, object?> record, ILogger logger)
    {
        foreach (var (_, predicate) in _checks)
        {
            if (predicate.Refusal(record, logger) is { IsSuccess: false } refused)
            {
                return refused;
            }
        }

        return Result.Succeeded();
    }

    /// <summary>
    /// Asks the checks in order and returns the name of the first the record fails, or <see langword="null"/> when it
    /// passes them all. Ask <see cref="Refusal"/> first.
    /// </summary>
    public string? FirstFailed(IDictionary<string, object?> record)
    {
        foreach (var (name, predicate) in _checks)
        {
            if (!predicate.Evaluate(record))
            {
                return name;
            }
        }

        return null;
    }

    [ReturnsResultCodes(21000, 91010)]
    [ReturnsResultCodeRange(20205, 20207)]
    private static Result<IRecordPredicate> Read(PipelineTransformConfiguration config, PipelineTransformCheckConfiguration check, ITransformContext context)
    {
        var expression = PipelineRunParameterReferences.Resolve(
            string.Concat("transform '", config.Name, "' check '", check.Name, "'"), check.Expression, context.Parameters, context.Logger.ForOwner<ValidateChecks>());
        return !expression.HasSucceeded(out var expressionValue)
            ? expression.PassUp<IRecordPredicate>()
            : RecordPredicates.Parse(expressionValue!, context.Logger);
    }
}
