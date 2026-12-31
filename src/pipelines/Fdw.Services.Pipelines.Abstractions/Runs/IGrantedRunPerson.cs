using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Pipelines.Abstractions.Runs;

/// <summary>
/// Says who a start that names a stored grant (<see cref="PipelineStart.RunGrantId"/>) acts as: the person the grant names, once the grant and the person are judged now.
/// </summary>
/// <remarks>
/// The judgment is the one a schedule's fire gets (FDW-6144): the grant is read in the caller's tenant, it has not ended and was not revoked, it allows every permission the run's
/// roles carry, and the person may still act in the run's tenant (the judgment every run that acts as a person gets). Each refusal is a coded message of its own. The host that
/// runs pipelines registers it; <see cref="IPipelineRuns.Start"/> refuses a start that names a grant in a host that has none.
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IGrantedRunPerson
{
    /// <summary>Judges the grant a start names and the person it names.</summary>
    /// <param name="start">The grant and the run it is for.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The person the run acts as; or the refusal naming why the grant or the person does not allow the run.</returns>
    Task<Result<Guid>> Judge(GrantedRunStart start, CancellationToken cancellationToken = default);
}
