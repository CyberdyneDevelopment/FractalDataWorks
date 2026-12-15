namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>An evaluation whose evaluator could not judge a subject (FDW-9499). It is neither a fire nor a clear: none of its rules was matched.</summary>
/// <param name="EvaluationName">The evaluation.</param>
/// <param name="Reason">Why the subject was not judged.</param>
/// <param name="Detail">A sentence saying what kept it from being judged.</param>
public sealed record EvaluationUnjudged(string EvaluationName, INotJudgedReason Reason, string Detail);
