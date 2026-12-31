using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Escalation;

/// <summary>
/// MessageLogging for the alerts escalation policies walk (FDW-3863). EventIds: 11020-11026 (alerts opened, levels sent, alerts taken or closed, a policy looked for again after the published changes), 21007-21008 and 31005-31006
/// (a policy or alert that cannot be used or found), 41005 (an alert whose state does not allow the action), 61001-61004 (settings and the store), 61005 (a policy of another tenant), 71005-71007 (a store
/// or a send that failed).
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("ESCALATIONALERT")]
public static partial class EscalationAlertLog<T>
{
    /// <summary>Logs an alert opened.</summary>
    [MessageLogging(EventId = 11020, Level = LogLevel.Warning, Message = "Alert {alertId} opened for evaluation '{evaluation}' of {subjectKind} '{subjectName}' on policy '{policy}'", ClientMessage = "Alert {alertId} opened for evaluation '{evaluation}' of {subjectKind} '{subjectName}' on policy '{policy}'")]
    public static partial IGenericMessage AlertOpened(ILogger<T> logger, Guid alertId, string evaluation, string subjectKind, string subjectName, string policy);

    /// <summary>Logs an evaluation that fired while its alert was open.</summary>
    [MessageLogging(EventId = 11021, Level = LogLevel.Information, Message = "Evaluation '{evaluation}' of {subjectKind} '{subjectName}' fired again; alert {alertId} is already open")]
    public static partial IGenericMessage AlertAlreadyOpen(ILogger<T> logger, string evaluation, string subjectKind, string subjectName, Guid alertId);

    /// <summary>Logs an evaluation that fired within its policy's cooldown.</summary>
    [MessageLogging(EventId = 11022, Level = LogLevel.Information, Message = "Evaluation '{evaluation}' of {subjectKind} '{subjectName}' fired, but policy '{policy}' is cooling down since the last alert was resolved")]
    public static partial IGenericMessage AlertCoolingDown(ILogger<T> logger, string evaluation, string subjectKind, string subjectName, string policy);

    /// <summary>Logs a level sent.</summary>
    [MessageLogging(EventId = 11023, Level = LogLevel.Warning, Message = "Alert {alertId} reached level {level} of policy '{policy}' and sent it through '{channel}'", ClientMessage = "Alert {alertId} reached level {level} of policy '{policy}' and sent it through '{channel}'")]
    public static partial IGenericMessage LevelSent(ILogger<T> logger, Guid alertId, int level, string policy, string channel);

    /// <summary>Logs an alert acknowledged.</summary>
    [MessageLogging(EventId = 11024, Level = LogLevel.Information, Message = "Alert {alertId} was acknowledged by {actor}")]
    public static partial IGenericMessage AlertAcknowledged(ILogger<T> logger, Guid alertId, string actor);

    /// <summary>Logs an alert resolved.</summary>
    [MessageLogging(EventId = 11025, Level = LogLevel.Information, Message = "Alert {alertId} was resolved by {actor}")]
    public static partial IGenericMessage AlertResolved(ILogger<T> logger, Guid alertId, string actor);

    /// <summary>Logs a policy that this host's cached list did not hold, looked for again after the published changes were looked at (FDW-8238).</summary>
    [MessageLogging(EventId = 11026, Level = LogLevel.Information, Message = "Alert policy {policyId} is not in this host's list; looked at the changes other hosts published ({changed} dropped) and read the list again")]
    public static partial IGenericMessage PolicyLookedForAgain(ILogger<T> logger, Guid policyId, int changed);

    /// <summary>Logs a policy that is not enabled, so no alert can use it (FDW-4874).</summary>
    [MessageLogging(EventId = 21007, Level = LogLevel.Warning, Message = "Escalation policy '{policy}' is not enabled, so no alert can use it",
        ClientMessage = "Escalation policy '{policy}' is not enabled; enable it before an alert can use it")]
    public static partial IGenericMessage PolicyNotEnabled(ILogger<T> logger, string policy);

    /// <summary>Logs a policy that states no level within its maximum level, so it has nothing to send (FDW-4874).</summary>
    [MessageLogging(EventId = 21009, Level = LogLevel.Warning, Message = "Escalation policy '{policy}' states no level within its maximum level, so it has nothing to send",
        ClientMessage = "Escalation policy '{policy}' states no level within its maximum level; add a level before an alert can use it")]
    public static partial IGenericMessage PolicyHasNoLevel(ILogger<T> logger, string policy);

    /// <summary>Logs a state that is not one of the alert states.</summary>
    [MessageLogging(EventId = 21008, Level = LogLevel.Warning, Message = "'{state}' is not an escalation alert state; the states are Firing, Acknowledged and Resolved", ClientMessage = "'{state}' is not an escalation alert state; the states are Firing, Acknowledged and Resolved")]
    public static partial IGenericMessage StateUnknown(ILogger<T> logger, string state);

    /// <summary>Logs a policy that does not exist.</summary>
    [MessageLogging(EventId = 31005, Level = LogLevel.Warning, Message = "Alert policy {policyId} was not found", ClientMessage = "Alert policy {policyId} was not found")]
    public static partial IGenericMessage PolicyNotFound(ILogger<T> logger, Guid policyId);

    /// <summary>Logs an alert that does not exist.</summary>
    [MessageLogging(EventId = 31006, Level = LogLevel.Warning, Message = "Escalation alert {alertId} was not found", ClientMessage = "Escalation alert {alertId} was not found")]
    public static partial IGenericMessage AlertNotFound(ILogger<T> logger, Guid alertId);

    /// <summary>Logs an action an alert's state does not allow.</summary>
    [MessageLogging(EventId = 41005, Level = LogLevel.Warning, Message = "Escalation alert {alertId} is {state}, which does not allow {action}", ClientMessage = "Escalation alert {alertId} is {state}, which does not allow {action}")]
    public static partial IGenericMessage AlertStateRefused(ILogger<T> logger, Guid alertId, string state, string action);

    /// <summary>Logs a host that names no operational store.</summary>
    [MessageLogging(EventId = 61001, Level = LogLevel.Error, Message = "The host names no operational store, so escalation alerts cannot be kept or read", ClientMessage = "The host names no operational store, so escalation alerts cannot be kept or read")]
    public static partial IGenericMessage StoreNotNamed(ILogger<T> logger);

    /// <summary>Logs the notification priority setting that is not set or names no priority.</summary>
    [MessageLogging(EventId = 61002, Level = LogLevel.Error, Message = "Alert {alertId} level {level} was not sent: the setting {setting} is not set to a notification priority (found '{value}')", ClientMessage = "Alert {alertId} level {level} was not sent: the setting {setting} is not set to a notification priority")]
    public static partial IGenericMessage PrioritySettingMissing(ILogger<T> logger, Guid alertId, int level, string setting, string? value);

    /// <summary>Logs the advance interval setting that is not set or not positive.</summary>
    [MessageLogging(EventId = 61003, Level = LogLevel.Error, Message = "The escalation timer does not start: the setting {setting} is not set to a positive number of seconds", ClientMessage = "The escalation timer does not start: the setting {setting} is not set to a positive number of seconds")]
    public static partial IGenericMessage AdvanceIntervalMissing(ILogger<T> logger, string setting);

    /// <summary>Logs the advance interval setting that could not be read (FDW-8119).</summary>
    [MessageLogging(EventId = 61004, Level = LogLevel.Error, Message = "The escalation timer does not start: the setting {setting} could not be read ({reason}), and no interval is assumed", ClientMessage = "The escalation timer does not start: the setting {setting} could not be read, and no interval is assumed")]
    public static partial IGenericMessage AdvanceIntervalUnreadable(ILogger<T> logger, string setting, string reason);

    /// <summary>Logs an Alert policy that was named for a subject of a tenant it does not belong to, so it opens and sends nothing.</summary>
    [MessageLogging(EventId = 61005, Level = LogLevel.Warning, Message = "Alert policy '{policy}' declined: it belongs to another tenant than '{tenantId}', whose alert this is, and is not one of the platform's",
        ClientMessage = "Alert policy '{policy}' belongs to another tenant than the alert, so it sends nothing")]
    public static partial IGenericMessage PolicyOfAnotherTenant(ILogger<T> logger, string policy, Guid tenantId);

    /// <summary>Logs an alert that could not be kept.</summary>
    [MessageLogging(EventId = 71005, Level = LogLevel.Error, Message = "Escalation alert {alertId} could not be written: {reason}", ClientMessage = "Escalation alert {alertId} could not be written")]
    public static partial IGenericMessage AlertNotKept(ILogger<T> logger, Guid alertId, string? reason);

    /// <summary>Logs alerts that could not be read.</summary>
    [MessageLogging(EventId = 71006, Level = LogLevel.Error, Message = "Escalation alerts could not be read: {reason}", ClientMessage = "Escalation alerts could not be read")]
    public static partial IGenericMessage AlertsNotRead(ILogger<T> logger, string? reason);

    /// <summary>Logs a level that could not be sent.</summary>
    [MessageLogging(EventId = 71007, Level = LogLevel.Error, Message = "Alert {alertId} level {level} of policy '{policy}' could not be sent through '{channel}': {reason}", ClientMessage = "Alert {alertId} level {level} of policy '{policy}' could not be sent through '{channel}'")]
    public static partial IGenericMessage LevelNotSent(ILogger<T> logger, Guid alertId, int level, string policy, string channel, string? reason);

    /// <summary>Error: acknowledging an alert needs who acknowledges it; an empty name is refused.</summary>
    [MessageLogging(EventId = 21800, Level = LogLevel.Error,
        Message = "Acknowledging escalation alert {alertId} needs who acknowledges it, and the name given is empty", ClientMessage = "Acknowledging escalation alert {alertId} needs who acknowledges it, and the name given is empty")]
    public static partial IGenericMessage AcknowledgedByRequired(ILogger<T> logger, Guid alertId);

    /// <summary>Error: resolving an alert needs who resolves it; an empty name is refused.</summary>
    [MessageLogging(EventId = 21801, Level = LogLevel.Error,
        Message = "Resolving escalation alert {alertId} needs who resolves it, and the name given is empty", ClientMessage = "Resolving escalation alert {alertId} needs who resolves it, and the name given is empty")]
    public static partial IGenericMessage ResolvedByRequired(ILogger<T> logger, Guid alertId);
}
