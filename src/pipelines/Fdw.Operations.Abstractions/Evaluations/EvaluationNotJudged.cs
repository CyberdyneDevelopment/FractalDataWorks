namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>Figures of a subject that could not be judged (FDW-7477): the evaluations could not be read, or the wait for them passed its limit. This is not a match and not a clear.</summary>
/// <param name="SubjectName">The subject whose figures were not judged; a component is "pipeline/component".</param>
/// <param name="Reason">Why.</param>
public sealed record EvaluationNotJudged(string SubjectName, string Reason);
