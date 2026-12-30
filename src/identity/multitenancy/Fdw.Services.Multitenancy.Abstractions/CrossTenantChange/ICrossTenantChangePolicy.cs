using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Multitenancy.Abstractions;

/// <summary>
/// Decides whether the caller may change an object that belongs to another tenant (FDW-4459).
/// </summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface ICrossTenantChangePolicy
{
    /// <summary>Decides whether a change is allowed.</summary>
    /// <param name="changeName">The setting that governs the kind of change: a field of <see cref="CrossTenantChangeOption"/>.</param>
    /// <param name="ownerTenantId">The tenant the object belongs to.</param>
    /// <param name="actorTenantId">The caller's active tenant; null when the caller has none.</param>
    /// <param name="cancellationToken">Cancels the read of the setting.</param>
    /// <returns>Success when the change is allowed; a Forbidden failure that names the setting when it is not; another failure when the setting is declared nowhere.</returns>
    /// <remarks>Replaces <c>Permit</c> (FDW-9091): the answer is read from the settings, which is a read of the configuration store, so it is awaited and takes the caller's token.</remarks>
    Task<Result> Permit(string changeName, Guid ownerTenantId, Guid? actorTenantId, CancellationToken cancellationToken = default);
}
