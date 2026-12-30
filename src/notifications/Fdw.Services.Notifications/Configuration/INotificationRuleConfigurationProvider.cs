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
}
