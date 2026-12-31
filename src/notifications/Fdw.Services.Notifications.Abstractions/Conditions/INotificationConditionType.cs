using Fdw.Collections;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Notifications.Abstractions;

/// <summary>
/// Interface for notification condition types with evaluation behavior.
/// </summary>
public interface INotificationConditionType : ITypeOption<int, NotificationConditionTypeBase>
{
    /// <summary>
    /// Gets the Material Symbols icon name for this condition type.
    /// </summary>
    string Icon { get; }

    /// <summary>
    /// Gets the semantic color role for this condition type (Primary, Success, Warning, Error, Info, ...).
    /// </summary>
    string Color { get; }

    /// <summary>
    /// Evaluates whether this condition is met.
    /// </summary>
    /// <param name="context">The notification evaluation context.</param>
    /// <param name="logger">The logger a refusal writes its line to.</param>
    /// <returns>Success with true if condition is met, false otherwise.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    Result<bool> Evaluate(NotificationContext context, ILogger logger);
}
