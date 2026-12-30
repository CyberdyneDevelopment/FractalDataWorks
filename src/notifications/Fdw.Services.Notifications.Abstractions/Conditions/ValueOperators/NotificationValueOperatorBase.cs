using Fdw.Collections;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Notifications.Abstractions;

/// <summary>
/// Base class for the operators of the value rule.
/// </summary>
public abstract class NotificationValueOperatorBase : TypeOptionBase<NotificationValueOperatorBase>, INotificationValueOperator
{
    /// <summary>
    /// Initializes a new instance of the <see cref="NotificationValueOperatorBase"/> class.
    /// </summary>
    /// <param name="name">The name a rule states the operator by.</param>
    protected NotificationValueOperatorBase(string name)
        : base(name)
    {
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public abstract Result<bool> Compare(string ruleName, string actualValue, string comparisonValue, ILogger logger);
}
