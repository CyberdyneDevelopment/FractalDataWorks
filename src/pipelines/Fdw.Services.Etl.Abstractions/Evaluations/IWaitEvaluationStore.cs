using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Etl.Abstractions.Evaluations;

/// <summary>Reads and writes the level of evaluations on waiting runs an owner states (FDW-3161).</summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IWaitEvaluationStore
{
    /// <summary>Reads the level an owner states.</summary>
    /// <param name="ownerKind">The kind of the owner, as <c>WaitEvaluationOwners</c> names it.</param>
    /// <param name="ownerName">The name of the pipeline or schedule; none for the server.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The level; an owner that states none answers Inherit with no evaluations. A failure naming why when the owner does not exist or the level cannot be read.</returns>
    Task<Result<WaitEvaluationLevelPayload>> Read(string ownerKind, string? ownerName, CancellationToken cancellationToken = default);

    /// <summary>Judges and writes the level an owner states, its mode and its evaluations together.</summary>
    /// <param name="ownerKind">The kind of the owner, as <c>WaitEvaluationOwners</c> names it.</param>
    /// <param name="ownerName">The name of the pipeline or schedule; none for the server.</param>
    /// <param name="level">The level.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The level as a later read answers it; a refusal naming the member and why, or the failure to write it.</returns>
    Task<Result<WaitEvaluationLevelPayload>> Write(string ownerKind, string? ownerName, WaitEvaluationLevelPayload level, CancellationToken cancellationToken = default);
}
