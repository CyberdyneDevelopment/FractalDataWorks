using Fdw.Collections.Attributes;
using Fdw.Services.Configuration;
using Fdw.Services.Notifications.Configuration;

namespace Fdw.Services.Notifications.Commands;

/// <summary>ConfigurationCommands TypeOption for the recipients stored on a notification rule (notify.NotificationRecipient).</summary>
[TypeOption(typeof(ConfigurationCommands), "NotificationRecipient")]
public sealed class NotificationRecipientConfigurationCommand : ConfigurationCommandBase<NotificationRecipientConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="NotificationRecipientConfigurationCommand"/> class.</summary>
    public NotificationRecipientConfigurationCommand() : base("NotificationRecipient") { }
}
