using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Results;

namespace Fdw.Operations;

/// <summary>Judges who may change which evaluations a subject has, for the kinds a domain owns (FDW-11040).</summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IEvaluationSubjectChangeRight
{
    /// <summary>Whether this judges subjects of the kind.</summary>
    /// <param name="kind">The subject kind.</param>
    /// <returns>True when it does.</returns>
    bool Judges(IEvaluationSubjectKind kind);

    /// <summary>Judges whether the caller may change the subject's evaluations.</summary>
    /// <param name="kind">The subject kind.</param>
    /// <param name="subjectId">The subject's durable id.</param>
    /// <param name="cancellationToken">Cancels the judgment.</param>
    /// <returns>Success, or why not.</returns>
    Task<Result> MayChange(IEvaluationSubjectKind kind, Guid subjectId, CancellationToken cancellationToken = default);

    /// <summary>Whether the subject is still there, read as whoever the caller's context states.</summary>
    /// <param name="kind">The subject's kind, one this judges.</param>
    /// <param name="subjectId">The subject.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns><see langword="false"/> when the subject is gone; a failure when that could not be read.</returns>
    Task<Result<bool>> Exists(IEvaluationSubjectKind kind, Guid subjectId, CancellationToken cancellationToken = default);
}
