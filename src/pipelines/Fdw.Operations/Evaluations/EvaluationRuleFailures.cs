using System;
using Fdw.Operations.Abstractions.Results;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Evaluations;

/// <summary>The failures of reading a stored evaluation (FDW-3936).</summary>
internal static class EvaluationRuleFailures
{
    /// <summary>A rule that cannot be used.</summary>
    /// <param name="evaluation">The evaluation.</param>
    /// <param name="rule">The rule, counted from 1.</param>
    /// <param name="reason">What is wrong with it.</param>
    /// <param name="logger">The logger the failure writes its line to.</param>
    /// <returns>The failure.</returns>
    public static IGenericResult RuleInvalid(string evaluation, int rule, string reason, ILogger logger) =>
        GenericResult.Failure(
            OperationsResultCodes.ByName("EvaluationRuleInvalid"),
            logger,
            ResultDetails.Create().With("Evaluation", evaluation).With("Rule", rule).With("Reason", reason));

    /// <summary>A parameter that cannot be used.</summary>
    /// <param name="evaluation">The evaluation.</param>
    /// <param name="parameter">The parameter name.</param>
    /// <param name="reason">What is wrong with it.</param>
    /// <param name="logger">The logger the failure writes its line to.</param>
    /// <returns>The failure.</returns>
    public static IGenericResult ParameterInvalid(string evaluation, string parameter, string reason, ILogger logger) =>
        GenericResult.Failure(
            OperationsResultCodes.ByName("EvaluationParameterInvalid"),
            logger,
            ResultDetails.Create().With("Evaluation", evaluation).With("Reason", $"'{parameter}': {reason}"));

    /// <summary>An evaluation whose type is not an evaluation type.</summary>
    /// <param name="evaluation">The evaluation.</param>
    /// <param name="type">The type name it carries.</param>
    /// <param name="logger">The logger the failure writes its line to.</param>
    /// <returns>The failure.</returns>
    public static IGenericResult TypeUnknown(string evaluation, string type, ILogger logger) =>
        GenericResult.Failure(
            OperationsResultCodes.ByName("EvaluationTypeUnknown"),
            logger,
            ResultDetails.Create().With("Evaluation", evaluation).With("Type", type));

    /// <summary>A subject kind that has no link table.</summary>
    /// <param name="kind">The kind.</param>
    /// <param name="logger">The logger the failure writes its line to.</param>
    /// <returns>The failure.</returns>
    public static IGenericResult KindUnknown(string kind, ILogger logger) =>
        GenericResult.Failure(OperationsResultCodes.ByName("EvaluationSubjectKindUnknown"),
            logger, ResultDetails.Create().With("Kind", kind));

    /// <summary>An evaluation attached to a subject of another kind than it judges.</summary>
    /// <param name="evaluation">The evaluation.</param>
    /// <param name="evaluationKind">The kind it judges.</param>
    /// <param name="kind">The kind it is attached to.</param>
    /// <param name="logger">The logger the failure writes its line to.</param>
    /// <returns>The failure.</returns>
    public static IGenericResult KindMismatch(string evaluation, string evaluationKind, string kind, ILogger logger) =>
        GenericResult.Failure(
            OperationsResultCodes.ByName("EvaluationSubjectKindMismatch"),
            logger,
            ResultDetails.Create().With("Evaluation", evaluation).With("EvaluationKind", evaluationKind).With("Kind", kind));

    /// <summary>An evaluation that does not exist.</summary>
    /// <param name="evaluation">The name asked for.</param>
    /// <param name="logger">The logger the failure writes its line to.</param>
    /// <returns>The failure.</returns>
    public static IGenericResult NotFound(string evaluation, ILogger logger) =>
        GenericResult.Failure(OperationsResultCodes.ByName("EvaluationNotFound"),
            logger, ResultDetails.Create().With("Evaluation", evaluation));

    /// <summary>An evaluation attached to a subject that does not exist (FDW-6221).</summary>
    /// <param name="evaluation">The evaluation.</param>
    /// <param name="kind">The kind of subject.</param>
    /// <param name="subject">The subject's Id.</param>
    /// <param name="logger">The logger the failure writes its line to.</param>
    /// <returns>The failure.</returns>
    public static IGenericResult SubjectNotFound(string evaluation, string kind, Guid subject, ILogger logger) =>
        GenericResult.Failure(
            OperationsResultCodes.ByName("EvaluationSubjectNotFound"),
            logger,
            ResultDetails.Create().With("Evaluation", evaluation).With("Kind", kind).With("Subject", subject.ToString("D")));

    /// <summary>An evaluation attached to a subject that was retired (FDW-6221).</summary>
    /// <param name="evaluation">The evaluation.</param>
    /// <param name="kind">The kind of subject.</param>
    /// <param name="subject">The subject's Id.</param>
    /// <param name="logger">The logger the failure writes its line to.</param>
    /// <returns>The failure.</returns>
    public static IGenericResult SubjectRetired(string evaluation, string kind, Guid subject, ILogger logger) =>
        GenericResult.Failure(
            OperationsResultCodes.ByName("EvaluationSubjectRetired"),
            logger,
            ResultDetails.Create().With("Evaluation", evaluation).With("Kind", kind).With("Subject", subject.ToString("D")));

    /// <summary>An evaluation attached to a subject that already has it.</summary>
    /// <param name="evaluation">The evaluation.</param>
    /// <param name="kind">The kind of subject.</param>
    /// <param name="subject">The subject's Id.</param>
    /// <param name="logger">The logger the failure writes its line to.</param>
    /// <returns>The failure.</returns>
    public static IGenericResult LinkExists(string evaluation, string kind, Guid subject, ILogger logger) =>
        GenericResult.Failure(
            OperationsResultCodes.ByName("EvaluationLinkExists"),
            logger,
            ResultDetails.Create().With("Evaluation", evaluation).With("Kind", kind).With("Subject", subject.ToString("D")));

    /// <summary>An evaluation detached from a subject that does not have it.</summary>
    /// <param name="evaluation">The evaluation.</param>
    /// <param name="kind">The kind of subject.</param>
    /// <param name="subject">The subject's Id.</param>
    /// <param name="logger">The logger the failure writes its line to.</param>
    /// <returns>The failure.</returns>
    public static IGenericResult LinkAbsent(string evaluation, string kind, Guid subject, ILogger logger) =>
        GenericResult.Failure(
            OperationsResultCodes.ByName("EvaluationLinkAbsent"),
            logger,
            ResultDetails.Create().With("Evaluation", evaluation).With("Kind", kind).With("Subject", subject.ToString("D")));
}
