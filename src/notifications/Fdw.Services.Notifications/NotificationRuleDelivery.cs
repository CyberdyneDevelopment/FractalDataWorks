using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Notifications.Abstractions;
using Fdw.Services.Notifications.Configuration;
using Fdw.Services.Notifications.Logging;
using Fdw.Services.Notifications.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Notifications;

/// <summary>
/// Sends one notification through one notification rule: the rule's severity becomes the priority, the rule's
/// notification service is resolved by name within the rule's own tenant, and the request goes to that service, addressed to the rule's stored
/// recipients and the recipients the notification names. Shared by every sender that notifies through a rule.
/// </summary>
public static class NotificationRuleDelivery
{
    /// <summary>
    /// Sends the notification through the rule.
    /// </summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="provider">Resolves the rule's notification service by name.</param>
    /// <param name="rules">Reads the tenant of the rule.</param>
    /// <param name="rule">The notification rule to send through.</param>
    /// <param name="notification">The notification to send.</param>
    /// <param name="logger">The logger the failures write to.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>
    /// Success when the service accepted the notification; otherwise a failure naming what was unusable, and NoRecipients, with nothing sent,
    /// when the service's channel needs a recipient and neither the rule nor the notification names one.
    /// </returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result> Deliver<TOwner>(
        INotificationServiceProvider provider,
        INotificationRuleConfigurationProvider rules,
        INotificationRuleImplementationConfiguration rule,
        RuleNotification notification,
        ILogger<TOwner> logger,
        CancellationToken cancellationToken = default)
    {
        var usable = await Usable(provider, rules, rule, logger, cancellationToken).ConfigureAwait(false);
        return usable.HasSucceeded(out var sender) && sender is not null
            ? await Send(sender, rule, notification, logger, cancellationToken).ConfigureAwait(false)
            : usable.PassUp();
    }

    /// <summary>
    /// Sends the notification through the rule when the rule can tell somebody by itself. A rule may exist only for a sender that brings the
    /// recipients or the payload with it, such as a pipeline's Send step; what is told to every rule passes over such a rule.
    /// </summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="provider">Resolves the rule's notification service by name.</param>
    /// <param name="rules">Reads the tenant of the rule.</param>
    /// <param name="rule">The notification rule to send through.</param>
    /// <param name="notification">The notification to send.</param>
    /// <param name="logger">The logger the failures write to.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>
    /// <see langword="true"/> when the service accepted the notification; <see langword="false"/>, with nothing sent, when the channel needs a
    /// recipient and there is none, or the service sends only payloads it handles and the notification has none of them; otherwise the failures
    /// of <see cref="Deliver"/>.
    /// </returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<bool>> DeliverIfAddressed<TOwner>(
        INotificationServiceProvider provider,
        INotificationRuleConfigurationProvider rules,
        INotificationRuleImplementationConfiguration rule,
        RuleNotification notification,
        ILogger<TOwner> logger,
        CancellationToken cancellationToken = default)
    {
        var usable = await Usable(provider, rules, rule, logger, cancellationToken).ConfigureAwait(false);
        if (!usable.HasSucceeded(out var sender) || sender is null)
            return usable.PassUp<bool>();

        if (!Addressed(sender.Service, rule, notification))
            return Result<bool>.Succeeded(false);

        var sent = await Send(sender, rule, notification, logger, cancellationToken).ConfigureAwait(false);
        return sent.IsSuccess ? Result<bool>.Succeeded(true) : sent.PassUp<bool>();
    }

    private static bool Addressed(INotificationService service, INotificationRuleImplementationConfiguration rule, RuleNotification notification)
    {
        if (service is IPayloadOnlyNotificationService payloads && (notification.Payload is not { } payload || !payloads.Handles(payload.TypeName)))
            return false;

        return service.Channel is not { RequiresRecipients: true } || Recipients(rule, notification).Count > 0;
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<RuleSender>> Usable<TOwner>(
        INotificationServiceProvider provider,
        INotificationRuleConfigurationProvider rules,
        INotificationRuleImplementationConfiguration rule,
        ILogger<TOwner> logger,
        CancellationToken cancellationToken)
    {
        if (!NotificationRuleSeverities.TryPriority(rule.Severity, out var priorityName))
        {
            return Failure.From(NotificationResultCodes.ByName("RuleSeverityInvalid"), logger, ResultDetails.Create().With("RuleName", rule.Name).With("Severity", rule.Severity));
        }

        var owner = await rules.TenantOf(rule.Id, cancellationToken).ConfigureAwait(false);
        if (!owner.HasSucceeded(out var tenant))
            return owner.PassUp<RuleSender>();

        var serviceResult = (await provider.GetInTenant(rule.NotificationServiceName, tenant, cancellationToken).ConfigureAwait(false)).NoValueWhenMissing();
        if (!serviceResult.HasSucceeded(out var serviceResultValue))
            return serviceResult.PassUp<RuleSender>();

        if (serviceResultValue is not INotificationService service)
        {
            return Failure.From(NotificationResultCodes.ByName("ChannelNotFound"),
                logger, ResultDetails.Create().With("ChannelName", rule.NotificationServiceName));
        }

        return Result<RuleSender>.Succeeded(new RuleSender(service, priorityName));
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result> Send<TOwner>(
        RuleSender sender, INotificationRuleImplementationConfiguration rule, RuleNotification notification, ILogger<TOwner> logger, CancellationToken cancellationToken)
    {
        var service = sender.Service;
        var recipients = Recipients(rule, notification);
        if (recipients.Count == 0 && service.Channel is { RequiresRecipients: true })
        {
            return Failure.From(NotificationResultCodes.ByName("NoRecipients"),
                logger,
                ResultDetails.Create().With("RuleName", rule.Name).With("ChannelName", rule.NotificationServiceName));
        }

        // Why the payload goes only to a service that handles its type (FDW-6138): every other service is sent the words, as before.
        var sendResult = notification.Payload is { } payload && service is IPayloadNotificationService payloadService && payloadService.Handles(payload.TypeName)
            ? await payloadService.SendPayload(
                new PayloadNotificationRequest(
                    channelName: rule.NotificationServiceType,
                    recipients: recipients,
                    subject: notification.Subject,
                    message: notification.Message,
                    priority: NotificationPriorities.ByName(sender.PriorityName),
                    payload: payload,
                    metadata: notification.Metadata,
                    correlationId: notification.CorrelationId),
                cancellationToken).ConfigureAwait(false)
            : await service.Send(
                new NotificationRequest(
                    channelName: rule.NotificationServiceType,
                    recipients: recipients,
                    subject: notification.Subject,
                    message: notification.Message,
                    priority: NotificationPriorities.ByName(sender.PriorityName),
                    metadata: notification.Metadata,
                    correlationId: notification.CorrelationId),
                cancellationToken).ConfigureAwait(false);
        if (sendResult.IsCancelled)
            return sendResult.WithoutValue();

        if (!sendResult.HasSucceeded(out _))
        {
            return sendResult.Chain(NotificationResultCodes.ByName("SendFailed"),
                logger, ResultDetails.Create().With("Message", sendResult.CurrentMessage)).PassUp();
        }

        RuleNotificationLog<TOwner>.RuleNotificationSent(logger, rule.Name, rule.NotificationServiceName);
        return Result.Succeeded();
    }

    private static List<string> Recipients(INotificationRuleImplementationConfiguration rule, RuleNotification notification)
    {
        var stored = (rule.Recipients ?? []).Where(recipient => recipient.IsEnabled).OrderBy(recipient => recipient.Ordinal).Select(recipient => recipient.Recipient);
        return stored.Concat(notification.Recipients ?? [])
            .Where(recipient => !string.IsNullOrWhiteSpace(recipient))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    // What a rule sends through: its notification service, and the priority its severity stands for.
    private sealed record RuleSender(INotificationService Service, string PriorityName);
}
