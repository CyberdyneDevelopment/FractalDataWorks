using Fdw.Abstractions;
using Fdw.Results;

namespace Fdw.Services.Notifications.Abstractions.Tests.Steps;

/// <summary>
/// What one scenario holds between its steps: what a notification request is made from and the request itself, the request builder and what
/// it built, the channel, the result, and the rule with its context, the logger it writes to and its last answer. Reqnroll hands the same instance to every step
/// class of a scenario. A value a scenario did not state stays null, so a step that needs it fails loud.
/// </summary>
internal sealed class NotificationScenario
{
    public string? ChannelName { get; set; }

    public List<string> Recipients { get; } = [];

    public string? Subject { get; set; }

    public string? Message { get; set; }

    public INotificationPriority? Priority { get; set; }

    public Dictionary<string, object?>? Metadata { get; set; }

    public string? CorrelationId { get; set; }

    public NotificationRequest? Request { get; set; }

    public IGenericCommand? Command { get; set; }

    public NotificationRequestBuilder? Builder { get; set; }

    public NotificationRequest? Built { get; set; }

    public NotificationChannelBase? Channel { get; set; }

    public string? RequestId { get; set; }

    public NotificationResult? Result { get; set; }

    public NotificationConditionTypeBase? Rule { get; set; }

    public NotificationContext Context { get; } = new();

    public CapturingLogger Logger { get; } = new();

    public IGenericResult<bool>? Answer { get; set; }
}
