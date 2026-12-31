using Fdw.Services.Abstractions;
using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Notifications.Abstractions;
using Fdw.Services.Notifications.Configuration;
using Fdw.Services.Notifications.Logging;
using Fdw.Services.Notifications.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Notifications;

/// <summary>
/// Sends a notification through a named notification rule: reads the rule, lets the rule's own conditions decide
/// whether it sends, then delivers through the rule's notification service.
/// </summary>
public sealed class RuleNotifier : IRuleNotifier
{
    private readonly INotificationRuleConfigurationProvider _rules;
    private readonly INotificationServiceProvider _services;
    private readonly ILogger<RuleNotifier> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="RuleNotifier"/> class.
    /// </summary>
    /// <param name="rules">Supplies the configured notification rules.</param>
    /// <param name="services">Resolves a rule's notification service by name.</param>
    /// <param name="logger">The logger instance.</param>
    public RuleNotifier(
        INotificationRuleConfigurationProvider rules,
        INotificationServiceProvider services,
        ILogger<RuleNotifier>? logger = null)
    {
        _rules = rules;
        _services = services;
        _logger = logger ?? NullLogger<RuleNotifier>.Instance;
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Exists(string ruleName, Guid? tenantId, CancellationToken cancellationToken = default)
    {
        var found = await Find(ruleName, tenantId, cancellationToken).ConfigureAwait(false);
        return found.IsSuccess ? Result.Succeeded() : found.PassUp();
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Notify(RuleNotification notification, CancellationToken cancellationToken = default)
    {
        var found = await Find(notification.RuleName, notification.TenantId, cancellationToken).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue))
        {
            return found.PassUp();
        }

        var rule = foundValue!;
        if (!rule.IsEnabled)
        {
            RuleNotificationLog<RuleNotifier>.RuleDeclined(_logger, rule.Name, "the rule is disabled");
            return Result.Succeeded();
        }

        if (!NotificationRuleScope.Covers(rule, notification.WorkflowId, notification.PipelineId, notification.ScheduleId))
        {
            RuleNotificationLog<RuleNotifier>.RuleDeclined(_logger, rule.Name, "the rule's scope does not cover this notification");
            return Result.Succeeded();
        }

        if (notification.TenantId is { } tenantId)
        {
            var hears = await NotificationRuleTenancy.Hears(_rules, rule, tenantId, _logger, cancellationToken).ConfigureAwait(false);
            if (!hears.HasSucceeded(out var told))
            {
                return hears.PassUp();
            }

            if (!told)
            {
                return Result.Succeeded();
            }
        }

        return await NotificationRuleDelivery.Deliver(_services, _rules, rule, notification, _logger, cancellationToken).ConfigureAwait(false);
    }

    // A failed read is passed up with its own code; only a rule that is not there answers RuleNotFound (FDW-8952).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<INotificationRuleImplementationConfiguration>> Find(string ruleName, Guid? tenantId, CancellationToken cancellationToken)
    {
        var read = tenantId is { } tenant
            ? await _rules.GetHeard(tenant, ruleName, cancellationToken).ConfigureAwait(false)
            : await _rules.Get(ruleName, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        var found = read.WhenAbsent(
            () => Failure.From(
                NotificationResultCodes.ByName("RuleNotFound"),
                _logger,
                ResultDetails.Create().With("RuleName", ruleName)));
        if (found.IsFailure)
        {
            RuleNotificationLog<RuleNotifier>.RuleReadFailed(_logger, ruleName, found.CurrentMessage);
        }

        return found;
    }
}
