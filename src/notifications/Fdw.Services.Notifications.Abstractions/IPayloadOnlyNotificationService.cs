namespace Fdw.Services.Notifications.Abstractions;

/// <summary>
/// A notification service that sends payloads of the types it handles and nothing else: a notification of words alone has no meaning on it, so
/// the end of a run, which is told in words, is not sent through a rule on such a service.
/// </summary>
public interface IPayloadOnlyNotificationService : IPayloadNotificationService
{
}
