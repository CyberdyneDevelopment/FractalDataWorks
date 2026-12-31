using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Results;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>
/// One configured evaluation's judgment of a subject (FDW-9499): built by its type's factory from its typed configuration, it measures the fields its type declares. Which rules
/// fire, and what their policies do, is the runner's (<see cref="IEvaluations{TSubject}"/>).
/// </summary>
/// <remarks>
/// Why <typeparamref name="TSubject"/> is contravariant: a type that judges every subject (Date, DateWindow) builds an evaluator of <see cref="IEvaluationSubject"/>, which
/// is then the evaluator of each subject record.
/// </remarks>
/// <typeparam name="TSubject">The subjects the evaluator judges.</typeparam>
public interface IEvaluator<in TSubject> : IEvaluatorService
    where TSubject : IEvaluationSubject
{
    /// <summary>Measures the subject.</summary>
    /// <param name="subject">The subject, with its facts.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The measured values, or that the subject could not be judged and why; a failure when what the evaluator reads could not be read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result<Measurement>> Measure(TSubject subject, CancellationToken cancellationToken = default);
}
