using System.Diagnostics.CodeAnalysis;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Notifications.Abstractions;

/// <summary>
/// Base class for the result codes of the notification rules.
/// </summary>
[ExcludeFromCodeCoverage]
public abstract class NotificationConditionResultCodeBase : ResultCodeBase
{
    /// <summary>
    /// Initializes a new instance for the Empty sentinel.
    /// </summary>
    protected NotificationConditionResultCodeBase()
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="NotificationConditionResultCodeBase"/> class with a categorized number identity.
    /// </summary>
    /// <param name="number">The categorized number: category * 10000 plus its place in the category.</param>
    /// <param name="name">The name the collection finds the code by.</param>
    /// <param name="severity">How serious the failure is.</param>
    /// <param name="messageTemplate">The message, with its details named in braces.</param>
    /// <param name="isRetryable">Whether trying again can succeed.</param>
    protected NotificationConditionResultCodeBase(
        int number,
        string name,
        IResultSeverity severity,
        string messageTemplate,
        bool isRetryable = false)
        : base(number, name, severity, messageTemplate, "NOTIFICATIONCONDITION", isRetryable)
    {
    }
}
