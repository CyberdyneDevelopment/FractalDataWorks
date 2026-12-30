using Fdw.Collections;
using Fdw.Collections.Attributes;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Notifications.Abstractions;

/// <summary>
/// TypeCollection for the result codes of the notification rules: what a rule answers, in place of whether it fires, when it cannot say.
/// </summary>
[TypeCollection(typeof(NotificationConditionResultCodeBase), typeof(IResultCode), typeof(NotificationConditionResultCodes))]
public abstract partial class NotificationConditionResultCodes : TypeCollectionBase<NotificationConditionResultCodeBase, IResultCode>
{
}
