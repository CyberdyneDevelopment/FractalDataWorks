using Fdw.Collections;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Notifications.Abstractions;

/// <summary>
/// Base class for notification condition types.
/// </summary>
public abstract class NotificationConditionTypeBase : TypeOptionBase<NotificationConditionTypeBase>, INotificationConditionType
{
    /// <summary>
    /// Initializes a new instance of the <see cref="NotificationConditionTypeBase"/> class.
    /// </summary>
    protected NotificationConditionTypeBase(
        string name,
        string icon,
        string color)
        : base(name)
    {
        Icon = icon;
        Color = color;
    }

    /// <inheritdoc />
    public string Icon { get; }

    /// <inheritdoc />
    public string Color { get; }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public abstract Result<bool> Evaluate(NotificationContext context, ILogger logger);
}
