using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>Finds the evaluations attached to a subject (FDW-3936), through the evaluation configuration provider and the subject's link table.</summary>
public interface IEvaluationSource
{
    /// <summary>Loads the evaluations attached to a subject, in the scope of its tenant.</summary>
    /// <param name="subject">The subject.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The evaluations, enabled or not; none when none is attached. A failure when they cannot be read.</returns>
    Task<IGenericResult<IReadOnlyList<IEvaluationDefinition>>> For(EvaluationSubject subject, CancellationToken cancellationToken = default);
}
