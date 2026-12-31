using Fdw.Services.Abstractions;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Results;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Results;
using Fdw.Services.Notifications;
using Fdw.Services.Notifications.Abstractions;
using Fdw.Services.Notifications.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Operations.Evaluations;

/// <summary>
/// Sends the notification rules of a Notify consequence (FDW-3936), through the same delivery the run notifications use. A host that has no notification service or rule
/// provider answers a failure, so the consequence fails loud.
/// </summary>
public sealed class EvaluationNotifier : IEvaluationNotifier
{
    private readonly INotificationServiceProvider? _services;
    private readonly INotificationRuleConfigurationProvider? _rules;
    private readonly ILogger<EvaluationNotifier> _logger;

    /// <summary>Initializes a new instance of the <see cref="EvaluationNotifier"/> class.</summary>
    /// <param name="services">The notification services; none when the host registered none.</param>
    /// <param name="rules">The notification rules; none when the host registered none.</param>
    /// <param name="logger">The logger.</param>
    public EvaluationNotifier(INotificationServiceProvider? services, INotificationRuleConfigurationProvider? rules, ILogger<EvaluationNotifier>? logger = null)
    {
        _services = services;
        _rules = rules;
        _logger = logger ?? NullLogger<EvaluationNotifier>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Notify(
        Guid tenantId, IReadOnlyList<Guid> rules, string subject, string message, IReadOnlyDictionary<string, object?> metadata, CancellationToken cancellationToken = default)
    {
        if (_services is null || _rules is null)
        {
            return Unavailable(_services is null ? nameof(INotificationServiceProvider) : nameof(INotificationRuleConfigurationProvider));
        }

        foreach (var id in rules)
        {
            var rule = await _rules.Get(id, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
            if (!rule.HasSucceeded(out var ruleValue) || ruleValue is null)
            {
                return rule.PassUp();
            }

            var hears = await NotificationRuleTenancy.Hears(_rules, ruleValue, tenantId, _logger, cancellationToken).ConfigureAwait(false);
            if (!hears.HasSucceeded(out var told))
            {
                return hears.PassUp();
            }

            if (!told)
            {
                continue;
            }

            var delivered = await NotificationRuleDelivery.Deliver(
                _services,
                _rules,
                ruleValue,
                new RuleNotification { RuleName = ruleValue.Name, Subject = subject, Message = message, Metadata = metadata },
                _logger,
                cancellationToken).ConfigureAwait(false);
            if (!delivered.IsSuccess)
            {
                return delivered;
            }
        }

        return Result.Succeeded();
    }

    [ReturnsResultCodes(20009, 60014)]
    private Result Unavailable(string service) =>
        Failure.From(OperationsResultCodes.ByName("PolicyServiceMissing"), _logger, ResultDetails.Create().With("Service", service).With("PolicyType", "Notify"));
}
