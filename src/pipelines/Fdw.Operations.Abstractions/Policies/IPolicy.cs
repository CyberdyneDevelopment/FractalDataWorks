using System.Threading;
using System.Threading.Tasks;
using Fdw.Abstractions;
using Fdw.Results;

namespace Fdw.Operations.Abstractions.Policies;

/// <summary>A configured policy, built by its type's factory (FDW-9493): what a rule does when it fires.</summary>
/// <typeparam name="TSubject">The subjects the policy is handed.</typeparam>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IPolicy<TSubject> : IGenericService
    where TSubject : IEvaluationSubject
{
    /// <summary>Does what the policy does.</summary>
    /// <param name="firing">The rule that fired and what it read.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Success, or a failure saying why the policy could not act.</returns>
    Task<Result> Act(PolicyFiring<TSubject> firing, CancellationToken cancellationToken = default);
}
