using Fdw.Abstractions;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>
/// An evaluator of any subject, as the evaluation domain builds and hands it (FDW-9499). The runner judging a subject reads it as the <see cref="IEvaluator{TSubject}"/> of that
/// subject; one that is not is an evaluation whose type does not judge the subject.
/// </summary>
public interface IEvaluatorService : IGenericService
{
}
