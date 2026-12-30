using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;

namespace Fdw.Services.Notifications.Abstractions;

/// <summary>
/// Resolves configured notification channels and routes each to the implementation provider that owns it.
/// </summary>
public interface INotificationConfigurationProvider
    : IDomainConfigurationProvider<INotificationImplementationConfiguration>
{
    /// <summary>Gets the channel a name stands for within one tenant, whatever tenants the caller's session reads.</summary>
    /// <param name="name">The channel's name.</param>
    /// <param name="tenantId">The tenant.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>
    /// The tenant's own channel, or the one the platform shares when the tenant has none, without the members another domain supplies, such as a description.
    /// A failure when there is neither, or when a read failed.
    /// </returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result<INotificationImplementationConfiguration>> GetInTenant(string name, Guid tenantId, CancellationToken cancellationToken = default);
}
