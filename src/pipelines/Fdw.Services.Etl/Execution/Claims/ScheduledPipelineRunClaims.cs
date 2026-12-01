using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Etl.Execution.Claims;

/// <summary>
/// The claim service as one run of a host with a scheduler calls it (FDW-8012): each call goes to the claim service, and where the run's claim then stands is told to the scheduler, so the run queue answers it.
/// A claim call that answers says <c>Waiting</c> or <c>Claimed</c>, a release that succeeds says the run holds no claim, and a call that fails changes nothing the scheduler was told.
/// </summary>
/// <param name="claims">The claim service.</param>
/// <param name="scheduler">The scheduler that lists the run.</param>
internal sealed class ScheduledPipelineRunClaims(IPipelineRunClaimService claims, PipelineRunScheduler scheduler) : IPipelineRunClaimService
{
    /// <inheritdoc />
    public async Task<IGenericResult<PipelineRunClaimOutcome>> Claim(PipelineRunClaimRequest request, CancellationToken cancellationToken = default)
    {
        var claimed = await claims.Claim(request, cancellationToken).ConfigureAwait(false);
        if (claimed.IsSuccess && claimed.Value is { } outcome)
        {
            scheduler.ClaimStands(request.ExecutionId, outcome.State);
        }

        return claimed;
    }

    /// <inheritdoc />
    public Task<IGenericResult<PipelineRunRenewed>> Renew(IReadOnlyList<Guid> executionIds, string executingHost, string? executingSlot, CancellationToken cancellationToken = default)
        => claims.Renew(executionIds, executingHost, executingSlot, cancellationToken);

    /// <inheritdoc />
    public async Task<IGenericResult<PipelineRunReleased>> Release(Guid executionId, CancellationToken cancellationToken = default)
    {
        var released = await claims.Release(executionId, cancellationToken).ConfigureAwait(false);
        if (released.IsSuccess)
        {
            scheduler.ClaimStands(executionId, null);
        }

        return released;
    }
}
