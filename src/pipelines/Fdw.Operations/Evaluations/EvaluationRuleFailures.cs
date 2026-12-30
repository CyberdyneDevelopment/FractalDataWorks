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
    [ReturnsResultCodes(20005)]
    public static Result RuleInvalid(string evaluation, int rule, string reason, ILogger logger) =>
        Failure.From(
            OperationsResultCodes.ByName("EvaluationRuleInvalid"),
            logger,
            ResultDetails.Create().With("Evaluation", evaluation).With("Rule", rule).With("Reason", reason));

    /// <summary>An evaluation whose type is not an evaluation type.</summary>
    /// <param name="evaluation">The evaluation.</param>
    /// <param name="type">The type name it carries.</param>
    /// <param name="logger">The logger the failure writes its line to.</param>
    /// <returns>The failure.</returns>
    [ReturnsResultCodes(20006)]
    public static Result TypeUnknown(string evaluation, string type, ILogger logger) =>
        Failure.From(
            OperationsResultCodes.ByName("EvaluationTypeUnknown"),
            logger,
            ResultDetails.Create().With("Evaluation", evaluation).With("Type", type));

    /// <summary>A subject kind that has no link table.</summary>
    /// <param name="kind">The kind.</param>
    /// <param name="logger">The logger the failure writes its line to.</param>
    /// <returns>The failure.</returns>
    [ReturnsResultCodes(20007)]
    public static Result KindUnknown(string kind, ILogger logger) =>
        Failure.From(OperationsResultCodes.ByName("EvaluationSubjectKindUnknown"),
            logger, ResultDetails.Create().With("Kind", kind));

    /// <summary>An evaluation that does not exist.</summary>
    /// <param name="evaluation">The name asked for.</param>
    /// <param name="logger">The logger the failure writes its line to.</param>
    /// <returns>The failure.</returns>
    [ReturnsResultCodes(31003)]
    public static Result NotFound(string evaluation, ILogger logger) =>
        Failure.From(OperationsResultCodes.ByName("EvaluationNotFound"),
            logger, ResultDetails.Create().With("Evaluation", evaluation));

    /// <summary>An evaluation attached to a subject that does not exist (FDW-6221).</summary>
    /// <param name="evaluation">The evaluation.</param>
    /// <param name="kind">The kind of subject.</param>
    /// <param name="subject">The subject's Id.</param>
    /// <param name="logger">The logger the failure writes its line to.</param>
    /// <returns>The failure.</returns>
    [ReturnsResultCodes(31005)]
    public static Result SubjectNotFound(string evaluation, string kind, Guid subject, ILogger logger) =>
        Failure.From(
            OperationsResultCodes.ByName("EvaluationSubjectNotFound"),
            logger,
            ResultDetails.Create().With("Evaluation", evaluation).With("Kind", kind).With("Subject", subject.ToString("D")));

    /// <summary>An evaluation attached to a subject that was retired (FDW-6221).</summary>
    /// <param name="evaluation">The evaluation.</param>
    /// <param name="kind">The kind of subject.</param>
    /// <param name="subject">The subject's Id.</param>
    /// <param name="logger">The logger the failure writes its line to.</param>
    /// <returns>The failure.</returns>
    [ReturnsResultCodes(41005)]
    public static Result SubjectRetired(string evaluation, string kind, Guid subject, ILogger logger) =>
        Failure.From(
            OperationsResultCodes.ByName("EvaluationSubjectRetired"),
            logger,
            ResultDetails.Create().With("Evaluation", evaluation).With("Kind", kind).With("Subject", subject.ToString("D")));

    /// <summary>An evaluation attached to a subject that already has it.</summary>
    /// <param name="evaluation">The evaluation.</param>
    /// <param name="kind">The kind of subject.</param>
    /// <param name="subject">The subject's Id.</param>
    /// <param name="logger">The logger the failure writes its line to.</param>
    /// <returns>The failure.</returns>
    [ReturnsResultCodes(41001)]
    public static Result LinkExists(string evaluation, string kind, Guid subject, ILogger logger) =>
        Failure.From(
            OperationsResultCodes.ByName("EvaluationLinkExists"),
            logger,
            ResultDetails.Create().With("Evaluation", evaluation).With("Kind", kind).With("Subject", subject.ToString("D")));

    /// <summary>An evaluation detached from a subject that does not have it.</summary>
    /// <param name="evaluation">The evaluation.</param>
    /// <param name="kind">The kind of subject.</param>
    /// <param name="subject">The subject's Id.</param>
    /// <param name="logger">The logger the failure writes its line to.</param>
    /// <returns>The failure.</returns>
    [ReturnsResultCodes(31004)]
    public static Result LinkAbsent(string evaluation, string kind, Guid subject, ILogger logger) =>
        Failure.From(
            OperationsResultCodes.ByName("EvaluationLinkAbsent"),
            logger,
            ResultDetails.Create().With("Evaluation", evaluation).With("Kind", kind).With("Subject", subject.ToString("D")));
}
