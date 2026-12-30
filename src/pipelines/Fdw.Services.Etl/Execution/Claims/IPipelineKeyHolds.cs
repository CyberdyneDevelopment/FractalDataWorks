using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Etl.Execution.Claims;

/// <summary>
/// The hold on a key (FDW-6939): a person stops the waiting runs on a key (one conversation) from starting, and later lets them go. The key is the key a pipeline states, in the tenant of the caller; the
/// hold is a row in the operational database, so it survives a restart and both copies of a host see it.
/// </summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IPipelineKeyHolds
{
    /// <summary>Places a hold on a key.</summary>
    /// <param name="tenantId">The tenant of the caller.</param>
    /// <param name="key">The key, as the pipeline's template expands it.</param>
    /// <param name="heldBy">The durable id of the person who places the hold.</param>
    /// <param name="reason">Why the key is held; stated, never assumed.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The hold, or a coded refusal: the key is already held (naming who holds it), no reason is stated, or the host names no operational connection.</returns>
    Task<Result<PipelineKeyHold>> Place(Guid tenantId, string key, Guid heldBy, string reason, CancellationToken cancellationToken = default);

    /// <summary>Releases the hold on a key, which promotes the waiting runs it was stopping.</summary>
    /// <param name="tenantId">The tenant of the caller.</param>
    /// <param name="key">The key.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Who had placed it and the runs promoted, or a coded refusal when the key is not held.</returns>
    Task<Result<PipelineKeyHoldReleased>> Release(Guid tenantId, string key, CancellationToken cancellationToken = default);

    /// <summary>Lists the holds that stand in a tenant (FDW-8012), the oldest first, a page at a time.</summary>
    /// <param name="tenantId">The tenant of the caller.</param>
    /// <param name="skip">How many holds to skip.</param>
    /// <param name="take">The most holds to answer.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The page and how many holds stand, or a coded failure: the holds could not be read, or a stored key is not the tenant's.</returns>
    Task<Result<PipelineKeyHoldPage>> List(Guid tenantId, int skip, int take, CancellationToken cancellationToken = default);

    /// <summary>Reads the holds that stand on keys, each in its own tenant, in one read for all of them (FDW-8012).</summary>
    /// <remarks>Checks no tenant: the caller asks only for the keys of runs it may list.</remarks>
    /// <param name="keys">The keys to look up.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>
    /// The hold of every key asked for that is held, a key that is not held having no entry; or a coded failure: the holds could not be read, or a stored row cannot be told apart by the keys asked for. A key
    /// is compared without regard to case or trailing spaces, as the operational database compares it.
    /// </returns>
    Task<Result<IReadOnlyDictionary<PipelineTenantKey, PipelineKeyStandingHold>>> Standing(IReadOnlyCollection<PipelineTenantKey> keys, CancellationToken cancellationToken = default);
}
