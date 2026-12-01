using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Configuration;
using Fdw.Results;

namespace Fdw.Operations;

/// <summary>Attaches evaluations to subjects and detaches them (FDW-3948), through the link table of the subject's kind.</summary>
public interface IEvaluationLinks
{
    /// <summary>Attaches an evaluation to a subject.</summary>
    /// <param name="subjectKind">A name of EvaluationSubjectKinds; it must be the kind the evaluation judges.</param>
    /// <param name="subjectId">The subject's Id in its domain table.</param>
    /// <param name="evaluationName">The evaluation's name.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Success; a failure when the evaluation does not exist, judges another kind, or is already attached.</returns>
    Task<IGenericResult> Attach(string subjectKind, Guid subjectId, string evaluationName, CancellationToken cancellationToken = default);

    /// <summary>Detaches an evaluation from a subject: the link is retired, never edited.</summary>
    /// <param name="subjectKind">A name of EvaluationSubjectKinds.</param>
    /// <param name="subjectId">The subject's Id in its domain table.</param>
    /// <param name="evaluationName">The evaluation's name.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Success; a failure when the evaluation does not exist or is not attached.</returns>
    Task<IGenericResult> Detach(string subjectKind, Guid subjectId, string evaluationName, CancellationToken cancellationToken = default);

    /// <summary>Reads the evaluations attached to a subject.</summary>
    /// <param name="subjectKind">A name of EvaluationSubjectKinds.</param>
    /// <param name="subjectId">The subject's Id in its domain table.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The evaluations, enabled or not; none when none is attached.</returns>
    Task<IGenericResult<IReadOnlyList<IEvaluationImplementationConfiguration>>> EvaluationsOf(string subjectKind, Guid subjectId, CancellationToken cancellationToken = default);
}
