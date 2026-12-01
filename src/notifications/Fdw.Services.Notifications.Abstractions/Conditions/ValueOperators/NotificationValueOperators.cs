using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Notifications.Abstractions;

/// <summary>
/// Collection of the operators of the value rule.
/// </summary>
[ExcludeFromCodeCoverage]
[TypeCollection(typeof(NotificationValueOperatorBase), typeof(INotificationValueOperator), typeof(NotificationValueOperators))]
public abstract partial class NotificationValueOperators : TypeCollectionBase<NotificationValueOperatorBase, INotificationValueOperator>
{
}
