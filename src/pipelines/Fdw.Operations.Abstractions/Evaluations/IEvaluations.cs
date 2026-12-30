using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Results;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>
/// The evaluations of one kind of subject (FDW-9499): the one call a subject's code makes when it reports. It reads the evaluations attached where the subject is, has each
/// evaluator measure it, matches the rules, has the policies of the rules that fire act, and keeps the judgment. The subject judges nothing itself.
/// </summary>
/// <typeparam name="TSubject">The subjects judged.</typeparam>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IEvaluations<TSubject>
    where TSubject : IEvaluationSubject
{
    /// <summary>
    /// Says which of many subjects have an evaluation attached, in one read, for a caller that has many to judge: it judges the others against none
    /// (<see cref="Judge(TSubject, IReadOnlyList{Evaluation{TSubject}}, CancellationToken)"/>) and asks the store nothing more for them.
    /// </summary>
    /// <param name="attachedAt">The kind the subjects are.</param>
    /// <param name="subjectIds">The subjects.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The subjects that may have an evaluation attached; an implementation that cannot tell answers all of them.</returns>
    Task<Result<IReadOnlyCollection<Guid>>> AttachedAmong(
        IEvaluationSubjectKind attachedAt, IReadOnlyCollection<Guid> subjectIds, CancellationToken cancellationToken = default);

    /// <summary>Judges the subject against every enabled evaluation attached where it is.</summary>
    /// <param name="subject">The subject, with its facts.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>
    /// Which rules fired, what their policies came to, and which evaluations could not judge the subject. A subject with no evaluation attached is not judged: the report is
    /// empty. A failure when the evaluations cannot be read; a policy that fails is in the report, and does not stop the rules after it.
    /// </returns>
    Task<Result<EvaluationReport>> Judge(TSubject subject, CancellationToken cancellationToken = default);

    /// <summary>
    /// Judges the subject against evaluations the caller already holds, instead of the ones attached where it is: a caller that resolves which evaluations apply by its own
    /// rule (the layers of a wait, for example) uses this. The measuring, the entries, the policies and the judgment kept are those of <see cref="Judge(TSubject, CancellationToken)"/>.
    /// </summary>
    /// <param name="subject">The subject, with its facts.</param>
    /// <param name="evaluations">The evaluations to judge it against.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The report, as <see cref="Judge(TSubject, CancellationToken)"/> answers it.</returns>
    Task<Result<EvaluationReport>> Judge(TSubject subject, IReadOnlyList<Evaluation<TSubject>> evaluations, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads the evaluations attached at another place that judge this subject (FDW-9499), built to be passed to <see cref="Judge(TSubject, IReadOnlyList{Evaluation{TSubject}}, CancellationToken)"/>:
    /// for a caller whose subject is judged by evaluations attached above it, such as a schedule's fire by the tenant's Server evaluations. An evaluation there whose type does not
    /// judge the subject is left out.
    /// </summary>
    /// <param name="subject">The subject the evaluations will judge.</param>
    /// <param name="attachedAt">The kind the evaluations are attached at.</param>
    /// <param name="attachedTo">The Id they are attached to there.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The enabled evaluations that judge the subject; a failure when they cannot be read or built.</returns>
    Task<Result<IReadOnlyList<Evaluation<TSubject>>>> Attached(TSubject subject, IEvaluationSubjectKind attachedAt, Guid attachedTo, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds what refuses a new run of the subject, without firing anything and without touching the entries: the rules whose policy acts at admission and whose criteria hold,
    /// then the holds policies keep open on the subject.
    /// </summary>
    /// <param name="subject">The subject, with its facts.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The matching rules in the order they are stated, then the open holds; a failure when the evaluations, a policy or the holds cannot be read.</returns>
    Task<Result<IReadOnlyList<EvaluationMatch>>> Holds(TSubject subject, CancellationToken cancellationToken = default);

    /// <summary>Finds what refuses a new run of the subject among evaluations the caller already holds, as <see cref="Holds(TSubject, CancellationToken)"/> does.</summary>
    /// <param name="subject">The subject, with its facts.</param>
    /// <param name="evaluations">The evaluations to look in.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The matches, as <see cref="Holds(TSubject, CancellationToken)"/> answers them.</returns>
    Task<Result<IReadOnlyList<EvaluationMatch>>> Holds(TSubject subject, IReadOnlyList<Evaluation<TSubject>> evaluations, CancellationToken cancellationToken = default);
}
