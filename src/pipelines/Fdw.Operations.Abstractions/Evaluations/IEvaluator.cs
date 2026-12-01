using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>
/// The one evaluator of evaluations (FDW-3936). A subject reports its values at its own point (a component finished, a run ended, a connect attempt) and calls
/// <see cref="Report"/>; it judges nothing itself.
/// </summary>
public interface IEvaluator
{
    /// <summary>Judges every enabled evaluation attached to the subject against the values and fires the consequence of each rule that matches.</summary>
    /// <param name="subject">What the values are about.</param>
    /// <param name="values">The values, by field name. A field an evaluation rule names that is not here leaves that rule not measured.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>
    /// Which rules fired and what their consequences came to. A subject with no evaluation attached is not judged: the report is empty, with 0 evaluations judged. A failure when
    /// the evaluations cannot be read; a consequence that fails is in the report, and does not stop the rules after it.
    /// </returns>
    Task<IGenericResult<EvaluationReport>> Report(EvaluationSubject subject, IReadOnlyDictionary<string, object?> values, CancellationToken cancellationToken = default);

    /// <summary>
    /// Judges a set of evaluations the caller already holds, instead of the ones attached to the subject. A caller that resolves which evaluations apply by its own rule
    /// (a layered one, for example) uses this; the judging, the entry tracking and the consequences are the same as <see cref="Report"/>.
    /// </summary>
    /// <param name="subject">What the values are about.</param>
    /// <param name="evaluations">The evaluations to judge.</param>
    /// <param name="values">The values, by field name.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The same report as <see cref="Report"/>.</returns>
    Task<IGenericResult<EvaluationReport>> Judge(
        EvaluationSubject subject, IReadOnlyList<IEvaluationDefinition> evaluations, IReadOnlyDictionary<string, object?> values, CancellationToken cancellationToken = default);

    /// <summary>Finds the rules of the evaluations that name a consequence and whose criteria hold, without firing anything and without touching the entry tracking.</summary>
    /// <param name="subject">What the values are about.</param>
    /// <param name="evaluations">The evaluations to read.</param>
    /// <param name="values">The values, by field name. A rule that names a value not reported does not match.</param>
    /// <param name="escalation">The consequence to look for, such as HoldNewRuns.</param>
    /// <returns>The matching rules, in the order they are stated.</returns>
    IReadOnlyList<EvaluationMatch> Holds(
        EvaluationSubject subject, IReadOnlyList<IEvaluationDefinition> evaluations, IReadOnlyDictionary<string, object?> values, string escalation);
}

/// <summary>
/// The evaluator of one kind of subject (FDW-7477): the same judging as <see cref="IEvaluator"/>, for a caller whose subjects are all of
/// <typeparamref name="TSubject"/>. A subject of another kind is refused, not judged.
/// </summary>
/// <typeparam name="TSubject">The kind of subject, an option of <c>EvaluationSubjectKinds</c>.</typeparam>
public interface IEvaluator<TSubject>
    where TSubject : IEvaluationSubjectKind
{
    /// <summary>Judges every enabled evaluation attached to the subject against the values and fires the result policy of each rule that matches.</summary>
    /// <param name="subject">What the values are about; its kind is <typeparamref name="TSubject"/>.</param>
    /// <param name="values">The values, by field name.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The report of <see cref="IEvaluator.Report"/>, or a failure when the subject is of another kind.</returns>
    Task<IGenericResult<EvaluationReport>> Report(EvaluationSubject subject, IReadOnlyDictionary<string, object?> values, CancellationToken cancellationToken = default);
}
