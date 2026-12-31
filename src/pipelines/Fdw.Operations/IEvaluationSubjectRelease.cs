using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Results;
using Fdw.Services.Configuration;

namespace Fdw.Operations;

/// <summary>Releases the evaluations attached to subjects that a configuration write removes (FDW-8120).</summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IEvaluationSubjectRelease
{
    /// <summary>
    /// Closes, marked deleted as a detach writes them, the current evaluation links of the subjects that the write running in <paramref name="unit"/> removes.
    /// </summary>
    /// <param name="kind">The kind of the removed subjects.</param>
    /// <param name="subjectIds">The durable Ids of the removed subjects.</param>
    /// <param name="unit">The unit of the write that removes them: the links close with it or not at all.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success; otherwise the failure that stops the write. A store whose schema does not declare the link container is refused.</returns>
    Task<Result> Release(
        IEvaluationSubjectKind kind, IReadOnlyCollection<Guid> subjectIds, ConfigurationWriteScope unit, CancellationToken cancellationToken = default);
}
