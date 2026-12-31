using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;

namespace Fdw.Services.Notifications.Configuration;

/// <summary>Supplies the configured NotificationRule members.</summary>
public interface INotificationRuleConfigurationProvider
    : IDomainConfigurationProvider<INotificationRuleImplementationConfiguration>,
      IDomainRecordProvider<NotificationRuleDomainConfiguration>,
      IDomainMemberPageProvider<INotificationRuleImplementationConfiguration>
{
    /// <summary>Reads the tenant a rule belongs to.</summary>
    /// <param name="id">The rule's durable Id.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The tenant; a failure when the rule or its tenant cannot be read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result<Guid>> TenantOf(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the notification rule that a name stands for in a run of a tenant: the tenant's own, or the one the platform shares when the tenant has none. A rule of any other tenant with
    /// the same name is not counted, so it never makes the name ambiguous.
    /// </summary>
    /// <param name="tenantId">The tenant whose run names the rule.</param>
    /// <param name="name">The rule's name.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>
    /// The rule; a rule of another tenant when only another tenant has the name, which then declines; no value when nobody has it; <c>ConfigurationNameAmbiguous</c> when the platform
    /// shares more than one; otherwise the failure of the read.
    /// </returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result<INotificationRuleImplementationConfiguration>> GetHeard(Guid tenantId, string name, CancellationToken cancellationToken = default);
}
