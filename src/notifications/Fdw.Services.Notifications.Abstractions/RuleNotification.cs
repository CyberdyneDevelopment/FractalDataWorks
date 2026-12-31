using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace Fdw.Services.Notifications.Abstractions;

/// <summary>
/// One notification to send through a named notification rule: the rule chooses the channel and severity, the caller
/// supplies the words and the scope the rule is matched against.
/// </summary>
[ExcludeFromCodeCoverage]
public sealed class RuleNotification
{
    /// <summary>Gets the name of the notification rule to send through.</summary>
    public required string RuleName { get; init; }

    /// <summary>Gets the subject line the rule's channel carries.</summary>
    public required string Subject { get; init; }

    /// <summary>Gets the message body, sent exactly as given.</summary>
    public required string Message { get; init; }

    /// <summary>Gets the pipeline the notification is about, matched against the rule's pipeline scope; null when none.</summary>
    public Guid? PipelineId { get; init; }

    /// <summary>Gets the schedule the notification is about, matched against the rule's schedule scope; null when none.</summary>
    public Guid? ScheduleId { get; init; }

    /// <summary>Gets the workflow the notification is about, matched against the rule's workflow scope; null when none.</summary>
    public Guid? WorkflowId { get; init; }

    /// <summary>
    /// Gets the tenant whose run the notification is about. The rule is then that tenant's own or the platform's, and a rule of another tenant declines; null when the notification is
    /// about no run, and the rule's tenant is then not asked.
    /// </summary>
    public Guid? TenantId { get; init; }

    /// <summary>Gets the metadata the channel carries with the notification.</summary>
    public required IReadOnlyDictionary<string, object?> Metadata { get; init; }

    /// <summary>Gets the correlation id the channel carries; null when the notification has none.</summary>
    public string? CorrelationId { get; init; }

    /// <summary>
    /// Gets the payload the notification carries besides its words (FDW-6138), or <see langword="null"/> for a notification of words only. A service that handles the payload's type receives it;
    /// every other service is sent the words.
    /// </summary>
    public NotificationPayload? Payload { get; init; }

    /// <summary>
    /// Gets the recipients the caller names for this one notification, such as the owner of the thing it is about. They are sent to with the
    /// recipients stored on the rule; none when the rule's own recipients are all it reaches.
    /// </summary>
    public IReadOnlyList<string> Recipients { get; init; } = [];
}
