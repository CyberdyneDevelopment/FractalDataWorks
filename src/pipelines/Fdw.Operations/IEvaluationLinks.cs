using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Configuration;
using Fdw.Results;

namespace Fdw.Operations;

/// <summary>Attaches evaluations to subjects and detaches them (FDW-3948), through the link table of the subject's kind.</summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IEvaluationLinks
{
    /// <summary>Attaches an evaluation to a subject.</summary>
    /// <param name="subjectKind">A name of EvaluationSubjectKinds; it must be the kind the evaluation judges.</param>
    /// <param name="subjectId">The subject's Id in its domain table.</param>
    /// <param name="evaluationName">The evaluation's name.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Success; a failure when the evaluation does not exist, judges another kind, or is already attached.</returns>
    Task<Result> Attach(string subjectKind, Guid subjectId, string evaluationName, CancellationToken cancellationToken = default);

    /// <summary>Detaches an evaluation from a subject: the link is retired, never edited.</summary>
    /// <param name="subjectKind">A name of EvaluationSubjectKinds.</param>
    /// <param name="subjectId">The subject's Id in its domain table.</param>
    /// <param name="evaluationName">The evaluation's name.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Success; a failure when the evaluation does not exist or is not attached.</returns>
    Task<Result> Detach(string subjectKind, Guid subjectId, string evaluationName, CancellationToken cancellationToken = default);

    /// <summary>Reads the evaluations attached to a subject.</summary>
    /// <param name="subjectKind">A name of EvaluationSubjectKinds.</param>
    /// <param name="subjectId">The subject's Id in its domain table.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The evaluations, enabled or not; none when none is attached.</returns>
    Task<Result<IReadOnlyList<IEvaluationImplementationConfiguration>>> EvaluationsOf(string subjectKind, Guid subjectId, CancellationToken cancellationToken = default);

    /// <summary>The subjects of one kind an evaluation is attached to (FDW-9497): the reverse of <see cref="EvaluationsOf"/>.</summary>
    /// <param name="subjectKind">The kind of subject, an option of EvaluationSubjectKinds.</param>
    /// <param name="evaluationId">The evaluation.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The ids of the subjects it is attached to; a failure when the kind is unknown or the links cannot be read.</returns>
    Task<Result<IReadOnlyList<Guid>>> SubjectsOf(string subjectKind, Guid evaluationId, CancellationToken cancellationToken = default);

    /// <summary>
    /// The links of one kind an evaluation has (FDW-9502): each subject with the tenant of its link. A sweep that judges subjects on a timer reads these, since it
    /// judges each subject under its own tenant and no other row it reads carries one.
    /// </summary>
    /// <param name="subjectKind">The kind of subject, an option of EvaluationSubjectKinds.</param>
    /// <param name="evaluationId">The evaluation.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The current links; a failure when the kind is unknown or the links cannot be read.</returns>
    Task<Result<IReadOnlyList<EvaluationSubjectLink>>> LinksOf(string subjectKind, Guid evaluationId, CancellationToken cancellationToken = default);
}
