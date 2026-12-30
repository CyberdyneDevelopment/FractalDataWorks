using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.ServiceTypes;

namespace Fdw.Services.Notifications.Abstractions;

/// <summary>
/// Resolves notification services by configuration name or id.
/// </summary>
/// <remarks>
/// The domain's name for the platform contract, rather than a bare
/// <c>IDomainServiceProvider&lt;IPlatformNotification, INotificationImplementationConfiguration&gt;</c> at every
/// injection site. It narrows the contract at the configuration arity, so the registration and
/// typed-configuration overloads stay reachable through it.
/// </remarks>
public interface INotificationServiceProvider
    : IDomainServiceProvider<IPlatformNotification, INotificationImplementationConfiguration>
{
    /// <summary>Resolves the channel a name stands for within one tenant, whatever tenants the caller's session reads.</summary>
    /// <param name="name">The channel's name.</param>
    /// <param name="tenantId">The tenant.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The tenant's own channel, or the one the platform shares when the tenant has none; a failure when there is neither or it cannot be built.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result<IPlatformNotification>> GetInTenant(string name, Guid tenantId, CancellationToken cancellationToken = default);
}
