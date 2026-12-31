using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Messaging.Logging;

/// <summary>
/// MessageLogging for messaging operations.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("MESSAGING")]
public static partial class MessagingLog<T>
{
    /// <summary>Logs message creation.</summary>
    [MessageLogging(EventId = 11000, Level = LogLevel.Information, Message = "Message created: {subject} for user {recipientUserId}")]
    public static partial IGenericMessage MessageCreated(ILogger<T> logger, string subject, string recipientUserId);

    /// <summary>Logs message query results.</summary>
    [MessageLogging(EventId = 11001, Level = LogLevel.Debug, Message = "Messages queried for user {userId}: {count} results")]
    public static partial IGenericMessage MessagesQueried(ILogger<T> logger, string userId, int count);

    /// <summary>Logs message delivery.</summary>
    [MessageLogging(EventId = 11002, Level = LogLevel.Debug, Message = "Message {messageId} marked as delivered")]
    public static partial IGenericMessage MessageDelivered(ILogger<T> logger, string messageId);

    /// <summary>Logs message read.</summary>
    [MessageLogging(EventId = 11003, Level = LogLevel.Debug, Message = "Message {messageId} marked as read")]
    public static partial IGenericMessage MessageRead(ILogger<T> logger, string messageId);

    /// <summary>Logs message archival.</summary>
    [MessageLogging(EventId = 11005, Level = LogLevel.Debug, Message = "Message {messageId} archived")]
    public static partial IGenericMessage MessageArchived(ILogger<T> logger, string messageId);

    /// <summary>Logs all messages marked as read for a user.</summary>
    [MessageLogging(EventId = 11006, Level = LogLevel.Information, Message = "All messages marked as read for user {userId}")]
    public static partial IGenericMessage AllMessagesRead(ILogger<T> logger, string userId);

    /// <summary>Logs access request creation.</summary>
    [MessageLogging(EventId = 11007, Level = LogLevel.Information, Message = "Access request created for resource '{resource}' by user {userId}")]
    public static partial IGenericMessage AccessRequestCreated(ILogger<T> logger, string resource, string userId);

    /// <summary>Logs access request approval.</summary>
    [MessageLogging(EventId = 11008, Level = LogLevel.Information, Message = "Access request {requestId} approved by {reviewerId}")]
    public static partial IGenericMessage AccessRequestApproved(ILogger<T> logger, string requestId, string reviewerId);

    /// <summary>Logs access request denial.</summary>
    [MessageLogging(EventId = 11009, Level = LogLevel.Information, Message = "Access request {requestId} denied by {reviewerId}")]
    public static partial IGenericMessage AccessRequestDenied(ILogger<T> logger, string requestId, string reviewerId);

    /// <summary>Logs message creation failure.</summary>
    [MessageLogging(EventId = 71000, Level = LogLevel.Error, Message = "Failed to create message: {error}")]
    public static partial IGenericMessage MessageCreationFailed(ILogger<T> logger, string error);

    /// <summary>Logs message query failure.</summary>
    [MessageLogging(EventId = 71001, Level = LogLevel.Error, Message = "Failed to query messages: {error}")]
    public static partial IGenericMessage MessageQueryFailed(ILogger<T> logger, string error);

    /// <summary>Logs message operation failure.</summary>
    [MessageLogging(EventId = 71002, Level = LogLevel.Error, Message = "Failed to update message {messageId}: {error}")]
    public static partial IGenericMessage MessageUpdateFailed(ILogger<T> logger, string messageId, string error);

    /// <summary>Logs a read message whose live notice was not sent.</summary>
    [MessageLogging(EventId = 71012, Level = LogLevel.Warning, Message = "Message {messageId} is marked read, but its recipient's screens were not told: {reason}")]
    public static partial IGenericMessage MessageReadNotShown(ILogger<T> logger, string messageId, string reason);

    /// <summary>Logs access request operation failure.</summary>
    [MessageLogging(EventId = 91000, Level = LogLevel.Error, Message = "Failed to process access request {requestId}: {error}")]
    public static partial IGenericMessage AccessRequestFailed(ILogger<T> logger, string requestId, string error);

    /// <summary>Logs that the messaging domain's configured store/path could not be resolved.</summary>
    /// <remarks>
    /// The domain row exists once no <c>ManagedConfiguration</c> row named "Messaging" is declared, or
    /// its DataStoreName/PathName is unset — either is an absence the no-fallbacks rule catches rather
    /// than defaulting to a store the deployment merely hopes exists.
    /// </remarks>
    [MessageLogging(EventId = 61003, Level = LogLevel.Error, Message = "The Messaging domain's DataStoreName/PathName could not be resolved: {error}")]
    public static partial IGenericMessage LocationNotConfigured(ILogger<T> logger, string error);

    /// <summary>Trace entry for CreateMessage.</summary>
    [MessageLogging(EventId = 11010, Level = LogLevel.Trace, Message = "Entering CreateMessage")]
    public static partial IGenericMessage TraceCreateMessageEntry(ILogger<T> logger);

    /// <summary>Trace entry for GetMessages.</summary>
    [MessageLogging(EventId = 11011, Level = LogLevel.Trace, Message = "Entering GetMessages")]
    public static partial IGenericMessage TraceGetMessagesEntry(ILogger<T> logger);

    /// <summary>Trace entry for MarkRead.</summary>
    [MessageLogging(EventId = 11012, Level = LogLevel.Trace, Message = "Entering MarkRead")]
    public static partial IGenericMessage TraceMarkReadEntry(ILogger<T> logger);

    /// <summary>Trace entry for GetMessage.</summary>
    [MessageLogging(EventId = 11013, Level = LogLevel.Trace, Message = "Entering GetMessage")]
    public static partial IGenericMessage TraceGetMessageEntry(ILogger<T> logger);

    /// <summary>Trace entry for GetUnreadCount.</summary>
    [MessageLogging(EventId = 11014, Level = LogLevel.Trace, Message = "Entering GetUnreadCount")]
    public static partial IGenericMessage TraceGetUnreadCountEntry(ILogger<T> logger);

    /// <summary>Trace entry for MarkDelivered.</summary>
    [MessageLogging(EventId = 11015, Level = LogLevel.Trace, Message = "Entering MarkDelivered")]
    public static partial IGenericMessage TraceMarkDeliveredEntry(ILogger<T> logger);

    /// <summary>Trace entry for Archive.</summary>
    [MessageLogging(EventId = 11017, Level = LogLevel.Trace, Message = "Entering Archive")]
    public static partial IGenericMessage TraceArchiveEntry(ILogger<T> logger);

    /// <summary>Trace entry for MarkAllRead.</summary>
    [MessageLogging(EventId = 11018, Level = LogLevel.Trace, Message = "Entering MarkAllRead")]
    public static partial IGenericMessage TraceMarkAllReadEntry(ILogger<T> logger);

    /// <summary>Trace entry for RequestAccess.</summary>
    [MessageLogging(EventId = 11019, Level = LogLevel.Trace, Message = "Entering RequestAccess")]
    public static partial IGenericMessage TraceRequestAccessEntry(ILogger<T> logger);

    /// <summary>Trace entry for Approve.</summary>
    [MessageLogging(EventId = 11020, Level = LogLevel.Trace, Message = "Entering Approve")]
    public static partial IGenericMessage TraceApproveEntry(ILogger<T> logger);

    /// <summary>Trace entry for Deny.</summary>
    [MessageLogging(EventId = 11021, Level = LogLevel.Trace, Message = "Entering Deny")]
    public static partial IGenericMessage TraceDenyEntry(ILogger<T> logger);

    /// <summary>Trace entry for GetPending.</summary>
    [MessageLogging(EventId = 11022, Level = LogLevel.Trace, Message = "Entering GetPending")]
    public static partial IGenericMessage TraceGetPendingEntry(ILogger<T> logger);

    /// <summary>Trace entry for GetForUser.</summary>
    [MessageLogging(EventId = 11023, Level = LogLevel.Trace, Message = "Entering GetForUser")]
    public static partial IGenericMessage TraceGetForUserEntry(ILogger<T> logger);

    /// <summary>Logs message not found.</summary>
    [MessageLogging(EventId = 31002, Level = LogLevel.Warning, Message = "Paging cursor message {messageId} is not in the queried set")]
    public static partial IGenericMessage PagingCursorNotFound(ILogger<T> logger, string messageId);

    [MessageLogging(EventId = 31003, Level = LogLevel.Warning, Message = "After and Before cannot both be supplied")]
    public static partial IGenericMessage PagingCursorsConflict(ILogger<T> logger);

    /// <summary>A list asked for newest-first order together with a cursor. A validation refusal (category 2): a cursor already names its direction.</summary>
    [MessageLogging(EventId = 21003, Level = LogLevel.Warning, Message = "Message list refused: an order cannot be combined with after or before",
        ClientMessage = "An order cannot be combined with after or before: a cursor already names its direction")]
    public static partial IGenericMessage PagingOrderWithCursor(ILogger<T> logger);

    [MessageLogging(EventId = 31000, Level = LogLevel.Warning, Message = "Message {messageId} not found",
        ClientMessage = "Message {messageId} was not found")]
    public static partial IGenericMessage MessageNotFound(ILogger<T> logger, string messageId);

    /// <summary>Logs access request not found.</summary>
    [MessageLogging(EventId = 31001, Level = LogLevel.Warning, Message = "Access request {requestId} not found")]
    public static partial IGenericMessage AccessRequestNotFound(ILogger<T> logger, string requestId);

    /// <summary>Trace entry for a UI comment operation.</summary>
    [MessageLogging(EventId = 11024, Level = LogLevel.Trace, Message = "Entering UI comment {operation}")]
    public static partial IGenericMessage TraceUiFeedbackEntry(ILogger<T> logger, string operation);

    /// <summary>Logs a UI comment saved.</summary>
    [MessageLogging(EventId = 11025, Level = LogLevel.Information, Message = "UI comment {feedbackId} saved by {author} on {route} with urgency {urgency}")]
    public static partial IGenericMessage UiFeedbackSaved(ILogger<T> logger, string feedbackId, string author, string route, string urgency);

    /// <summary>Logs a UI comment changed: its note edited, resolved, reopened or deleted.</summary>
    [MessageLogging(EventId = 11026, Level = LogLevel.Information, Message = "UI comment {feedbackId} {change} by {user}")]
    public static partial IGenericMessage UiFeedbackChanged(ILogger<T> logger, string feedbackId, string change, string user);

    /// <summary>A UI comment refused because a field was not sent. A validation refusal (category 2), answered with a client error that names the field.</summary>
    [MessageLogging(EventId = 21000, Level = LogLevel.Warning, Message = "UI comment refused: {field} is required",
        ClientMessage = "{field} is required")]
    public static partial IGenericMessage UiFeedbackFieldMissing(ILogger<T> logger, string field);

    /// <summary>A UI comment refused because a field was sent wrong. A validation refusal (category 2), answered with a client error that says what is wrong.</summary>
    [MessageLogging(EventId = 21001, Level = LogLevel.Warning, Message = "UI comment refused: {field} {reason}",
        ClientMessage = "{field} {reason}")]
    public static partial IGenericMessage UiFeedbackFieldInvalid(ILogger<T> logger, string field, string reason);

    /// <summary>A UI comment that does not exist, or is not in the caller's reach.</summary>
    [MessageLogging(EventId = 31004, Level = LogLevel.Warning, Message = "UI comment {feedbackId} not found")]
    public static partial IGenericMessage UiFeedbackNotFound(ILogger<T> logger, string feedbackId);

    /// <summary>A UI comment that is already in the state asked for. A conflict (category 4).</summary>
    [MessageLogging(EventId = 41000, Level = LogLevel.Warning, Message = "UI comment {feedbackId} is already {state}",
        ClientMessage = "The comment is already {state}")]
    public static partial IGenericMessage UiFeedbackWrongState(ILogger<T> logger, string feedbackId, string state);

    /// <summary>The caller has no signed-in user or tenant to act as. An authentication failure (category 5).</summary>
    [MessageLogging(EventId = 51001, Level = LogLevel.Warning, Message = "UI comment {operation} needs a signed-in caller with a user and a tenant")]
    public static partial IGenericMessage UiFeedbackCallerRequired(ILogger<T> logger, string operation);

    /// <summary>The comment is another person's, so the caller may not change or delete it. A forbidden refusal (category 10).</summary>
    [MessageLogging(EventId = 100000, Level = LogLevel.Warning, Message = "UI comment {feedbackId} belongs to another person; {user} may not {action} it",
        ClientMessage = "Only the person who left the comment can {action} it")]
    public static partial IGenericMessage UiFeedbackNotYours(ILogger<T> logger, string feedbackId, string user, string action);

    /// <summary>The store failed a UI comment operation.</summary>
    [MessageLogging(EventId = 71004, Level = LogLevel.Error, Message = "UI comment {operation} failed in the store: {error}")]
    public static partial IGenericMessage UiFeedbackStoreFailed(ILogger<T> logger, string operation, string? error);

    /// <summary>A UI comment operation failed in a way nothing anticipated.</summary>
    [MessageLogging(EventId = 91001, Level = LogLevel.Error, Message = "UI comment {operation} failed unexpectedly: {error}")]
    public static partial IGenericMessage UiFeedbackUnexpected(ILogger<T> logger, string operation, string? error);

    /// <summary>Saving a UI comment was cancelled after its first row was written; what was written is being removed again (FDW-7885).</summary>
    [MessageLogging(EventId = 11052, Level = LogLevel.Information, Message = "Saving UI comment {feedbackId} was cancelled; what was written is being removed again")]
    public static partial IGenericMessage UiFeedbackSaveCancelled(ILogger<T> logger, Guid feedbackId);

    /// <summary>A UI comment whose save was cancelled was left half made: what was written could not be removed again (FDW-7885).</summary>
    [MessageLogging(EventId = 71011, Level = LogLevel.Critical, Message = "UI comment {feedbackId} was left half made after its save was cancelled; remove it by hand: {reason}")]
    public static partial IGenericMessage UiFeedbackNotUndone(ILogger<T> logger, Guid feedbackId, string? reason);

    /// <summary>Logs the readers told about a new UI comment.</summary>
    // Why Debug, not Information: it fires on every save; the save itself is the Information record (UiFeedbackSaved).
    [MessageLogging(EventId = 11029, Level = LogLevel.Debug, Message = "UI comment {feedbackId}: {count} reader(s) told")]
    public static partial IGenericMessage UiFeedbackReadersTold(ILogger<T> logger, string feedbackId, int count);

    /// <summary>The comment was saved but one reader could not be told.</summary>
    [MessageLogging(EventId = 71005, Level = LogLevel.Error, Message = "UI comment {feedbackId} was saved but reader {userId} could not be told: {reason}")]
    public static partial IGenericMessage UiFeedbackReaderNotTold(ILogger<T> logger, string feedbackId, string userId, string? reason);

    /// <summary>The comment was saved but the people to tell could not be found.</summary>
    [MessageLogging(EventId = 71006, Level = LogLevel.Error, Message = "UI comment {feedbackId} was saved but its readers could not be found: {reason}")]
    public static partial IGenericMessage UiFeedbackReadersNotFound(ILogger<T> logger, string feedbackId, string? reason);

    /// <summary>Logs a person agreeing with a UI comment.</summary>
    [MessageLogging(EventId = 11030, Level = LogLevel.Information, Message = "UI comment {feedbackId} agreed with by {user}")]
    public static partial IGenericMessage UiFeedbackAgreed(ILogger<T> logger, string feedbackId, string user);

    /// <summary>Logs a person agreeing again with a comment they already agreed with; nothing changed.</summary>
    // Why Debug, not Information: a per-call outcome that changes nothing; Information is for what an operator would act on or audit.
    [MessageLogging(EventId = 11031, Level = LogLevel.Debug, Message = "UI comment {feedbackId} was already agreed with by {user}; nothing changed")]
    public static partial IGenericMessage UiFeedbackAlreadyAgreed(ILogger<T> logger, string feedbackId, string user);

    /// <summary>Logs a person taking back their agreement with a UI comment.</summary>
    [MessageLogging(EventId = 11032, Level = LogLevel.Information, Message = "UI comment {feedbackId}: {user} took back their agreement")]
    public static partial IGenericMessage UiFeedbackAgreementTakenBack(ILogger<T> logger, string feedbackId, string user);

    /// <summary>The person who left a comment tried to agree with it. A conflict (category 4): they are already counted by having written it.</summary>
    [MessageLogging(EventId = 41001, Level = LogLevel.Warning, Message = "UI comment {feedbackId} was left by {user}, who may not agree with it",
        ClientMessage = "You left this comment, so you cannot agree with it")]
    public static partial IGenericMessage UiFeedbackOwnComment(ILogger<T> logger, string feedbackId, string user);

    /// <summary>Logs a comment written on a UI note.</summary>
    [MessageLogging(EventId = 11033, Level = LogLevel.Information, Message = "UI comment {feedbackId} commented on by {user}")]
    public static partial IGenericMessage UiFeedbackCommented(ILogger<T> logger, string feedbackId, string user);

    /// <summary>Logs the answerers told about a new question.</summary>
    // Why Debug, not Information: it fires on every question saved; the save itself is the Information record (UiFeedbackSaved).
    [MessageLogging(EventId = 11034, Level = LogLevel.Debug, Message = "UI comment {feedbackId}: {count} answerer(s) holding {permission} told")]
    public static partial IGenericMessage UiFeedbackAnswerersTold(ILogger<T> logger, string feedbackId, int count, string permission);

    /// <summary>The question was saved but one answerer could not be told.</summary>
    [MessageLogging(EventId = 71007, Level = LogLevel.Error, Message = "UI comment {feedbackId} was saved but answerer {userId} could not be told: {reason}")]
    public static partial IGenericMessage UiFeedbackAnswererNotTold(ILogger<T> logger, string feedbackId, string userId, string? reason);

    /// <summary>The question was saved but the holders of the permission that answers for its screen could not be found.</summary>
    [MessageLogging(EventId = 71008, Level = LogLevel.Error, Message = "UI comment {feedbackId} was saved but the holders of {permission}, who answer for its screen, could not be found: {reason}")]
    public static partial IGenericMessage UiFeedbackAnswerersNotFound(ILogger<T> logger, string feedbackId, string permission, string? reason);

    /// <summary>
    /// Who answers for a screen cannot be read because the host registers no settings, or reading them failed. A configuration failure (category 6): the
    /// question is kept and told to its readers, and no one is taken to be an answerer.
    /// </summary>
    [MessageLogging(EventId = 61004, Level = LogLevel.Error, Message = "Who answers a question on {route} cannot be read: the setting {setting} {reason}")]
    public static partial IGenericMessage UiFeedbackAnswerersUnreadable(ILogger<T> logger, string route, string setting, string reason);

    /// <summary>
    /// The setting that says who answers for a screen is not a list of route prefixes and permissions. A configuration failure (category 6), never read as an
    /// empty list.
    /// </summary>
    [MessageLogging(EventId = 61005, Level = LogLevel.Error, Message = "The setting {setting} is not a list of route prefixes and permissions: {reason}")]
    public static partial IGenericMessage UiFeedbackAnswerersSettingInvalid(ILogger<T> logger, string setting, string reason);

    /// <summary>A person without the right to leave UI comments left one that is not only a question. A forbidden refusal (category 10).</summary>
    [MessageLogging(EventId = 100002, Level = LogLevel.Warning, Message = "{user} may not save a UI comment that is not a question without {permission}",
        ClientMessage = "Without {permission} you can only ask a question: give the comment the tags that ask for an answer, and no other")]
    public static partial IGenericMessage UiFeedbackOnlyQuestions(ILogger<T> logger, string user, string permission);

    /// <summary>A person who may see a comment but may not comment on it: they hold no right to leave comments, and it is not a question they asked or were asked. A forbidden refusal (category 10).</summary>
    [MessageLogging(EventId = 100003, Level = LogLevel.Warning, Message = "UI comment {feedbackId}: {user} may not comment on it without {permission}",
        ClientMessage = "Without {permission} you can comment only on a question you asked or were asked")]
    public static partial IGenericMessage UiFeedbackMayNotComment(ILogger<T> logger, string feedbackId, string user, string permission);

    // ── Alerts (FDW-2420) ────────────────────────────────────────────────────

    /// <summary>Trace entry for an alert operation.</summary>
    [MessageLogging(EventId = 11040, Level = LogLevel.Trace, Message = "Entering alert {operation}")]
    public static partial IGenericMessage TraceAlertEntry(ILogger<T> logger, string operation);

    /// <summary>Logs an action taken on an alert.</summary>
    [MessageLogging(EventId = 11041, Level = LogLevel.Information, Message = "Alert {kind} {alertId}: {user} took {action}")]
    public static partial IGenericMessage AlertActionApplied(ILogger<T> logger, string kind, string alertId, string user, string action);

    /// <summary>Logs an action asked for again on an alert that already carries it; nothing changed.</summary>
    // Why Debug, not Information: a per-call outcome that changes nothing; Information is for what an operator would act on or audit.
    [MessageLogging(EventId = 11042, Level = LogLevel.Debug, Message = "Alert {kind} {alertId} already carried {action} from {user}; nothing changed")]
    public static partial IGenericMessage AlertActionAlreadyTaken(ILogger<T> logger, string kind, string alertId, string user, string action);

    /// <summary>Logs a person taking back one of their own actions on an alert.</summary>
    [MessageLogging(EventId = 11043, Level = LogLevel.Information, Message = "Alert {kind} {alertId}: {user} took back {action}")]
    public static partial IGenericMessage AlertActionWithdrawn(ILogger<T> logger, string kind, string alertId, string user, string action);

    /// <summary>An alert question named a kind that no source answers for. A validation refusal (category 2).</summary>
    [MessageLogging(EventId = 21010, Level = LogLevel.Warning, Message = "Alert refused: {kind} is not a kind of alert; the kinds are {kinds}",
        ClientMessage = "kind {kind} is not a kind of alert; the kinds are {kinds}")]
    public static partial IGenericMessage AlertKindUnknown(ILogger<T> logger, string kind, string kinds);

    /// <summary>An alert action named an action that is not an option of the alert actions. A validation refusal (category 2).</summary>
    [MessageLogging(EventId = 21011, Level = LogLevel.Warning, Message = "Alert refused: {action} is not an alert action; the actions are {actions}",
        ClientMessage = "action {action} is not an alert action; the actions are {actions}")]
    public static partial IGenericMessage AlertActionUnknown(ILogger<T> logger, string action, string actions);

    /// <summary>An alert action was sent with a missing or wrong choice of length. A validation refusal (category 2).</summary>
    [MessageLogging(EventId = 21012, Level = LogLevel.Warning, Message = "Alert refused: choice for {action} {reason}",
        ClientMessage = "choice {reason}")]
    public static partial IGenericMessage AlertChoiceInvalid(ILogger<T> logger, string action, string reason);

    /// <summary>A question about alerts was put wrong. A validation refusal (category 2).</summary>
    [MessageLogging(EventId = 21013, Level = LogLevel.Warning, Message = "Alert refused: {field} {reason}",
        ClientMessage = "{field} {reason}")]
    public static partial IGenericMessage AlertAskedWrong(ILogger<T> logger, string field, string reason);

    /// <summary>An alert that does not exist, or is not in the caller's reach. A not-found refusal (category 3).</summary>
    [MessageLogging(EventId = 31010, Level = LogLevel.Warning, Message = "Alert {kind} {alertId} not found")]
    public static partial IGenericMessage AlertNotFound(ILogger<T> logger, string kind, string alertId);

    /// <summary>An action the kind of alert does not offer. A conflict (category 4).</summary>
    [MessageLogging(EventId = 41010, Level = LogLevel.Warning, Message = "Alert {kind} {alertId} does not offer {action}",
        ClientMessage = "This alert does not offer {action}")]
    public static partial IGenericMessage AlertActionNotOffered(ILogger<T> logger, string kind, string alertId, string action);

    /// <summary>An action taken for everyone that cannot be taken back by one person. A conflict (category 4).</summary>
    [MessageLogging(EventId = 41011, Level = LogLevel.Warning, Message = "Alert action {action} was taken for everyone and cannot be taken back by {user}",
        ClientMessage = "{action} was taken for everyone and cannot be taken back here")]
    public static partial IGenericMessage AlertActionNotYoursToTakeBack(ILogger<T> logger, string action, string user);

    /// <summary>The caller has no signed-in user to act as. An authentication failure (category 5).</summary>
    [MessageLogging(EventId = 51010, Level = LogLevel.Warning, Message = "Alert {operation} needs a signed-in caller with a user")]
    public static partial IGenericMessage AlertCallerRequired(ILogger<T> logger, string operation);

    /// <summary>The caller has no signed-in user or tenant, so no recipient or tenant to read a message for. An authentication failure (category 5).</summary>
    [MessageLogging(EventId = 51020, Level = LogLevel.Warning, Message = "Message {operation} needs a signed-in caller with a user and a tenant")]
    public static partial IGenericMessage MessageCallerRequired(ILogger<T> logger, string operation);

    /// <summary>The caller has no signed-in user or tenant, so no tenant's access requests to reach. An authentication failure (category 5).</summary>
    [MessageLogging(EventId = 51021, Level = LogLevel.Warning, Message = "Access request {operation} needs a signed-in caller and a tenant to act in")]
    public static partial IGenericMessage AccessRequestCallerRequired(ILogger<T> logger, string operation);

    /// <summary>The store failed an alert operation.</summary>
    [MessageLogging(EventId = 71010, Level = LogLevel.Error, Message = "Alert {operation} failed in the store: {error}")]
    public static partial IGenericMessage AlertStoreFailed(ILogger<T> logger, string operation, string? error);

    /// <summary>An action or an offer names an alert action that is not an option of the alert actions: something was removed that is still in use. An internal failure (category 9).</summary>
    [MessageLogging(EventId = 91010, Level = LogLevel.Error, Message = "Alert action {action} is named by {source} but is not an option of the alert actions")]
    public static partial IGenericMessage AlertActionNotDeclared(ILogger<T> logger, string action, string source);

    /// <summary>An alert operation failed in a way nothing anticipated.</summary>
    [MessageLogging(EventId = 91011, Level = LogLevel.Error, Message = "Alert {operation} failed unexpectedly: {error}")]
    public static partial IGenericMessage AlertUnexpected(ILogger<T> logger, string operation, string? error);

    /// <summary>The caller lacks the permission an alert action needs. A forbidden refusal (category 10).</summary>
    [MessageLogging(EventId = 100001, Level = LogLevel.Warning, Message = "{user} may not {action} an alert without the permission {permission}",
        ClientMessage = "You need the permission {permission} to {action} an alert")]
    public static partial IGenericMessage AlertActionForbidden(ILogger<T> logger, string user, string action, string permission);

    /// <summary>The caller asks for an action that counts for everyone on an alert of another tenant. A forbidden refusal (category 10).</summary>
    [MessageLogging(EventId = 100004, Level = LogLevel.Warning, Message = "{user} may not {action} alert {kind} {alertId} for everyone: it belongs to another tenant than the one they act in",
        ClientMessage = "This alert is not your organization's, so you cannot {action} it for everyone")]
    public static partial IGenericMessage AlertActionOfAnotherTenant(ILogger<T> logger, string user, string action, string kind, string alertId);

    /// <summary>Logs a company's choice of the actions a kind of alert offers.</summary>
    [MessageLogging(EventId = 11050, Level = LogLevel.Information, Message = "Alert kind {kind}: {user} chose {actions} for tenant {tenantId}")]
    public static partial IGenericMessage AlertKindActionsSet(ILogger<T> logger, string kind, string user, string actions, string tenantId);

    /// <summary>Logs a company going back to a kind of alert's own list of actions.</summary>
    [MessageLogging(EventId = 11051, Level = LogLevel.Information, Message = "Alert kind {kind}: {user} went back to the kind's own actions for tenant {tenantId}")]
    public static partial IGenericMessage AlertKindActionsReset(ILogger<T> logger, string kind, string user, string tenantId);

    /// <summary>The kind of alert a failed run is was asked for in a host that tracks no executions. A configuration failure (category 6).</summary>
    [MessageLogging(EventId = 61052, Level = LogLevel.Error, Message = "An alert of a failed run was asked for in a host that registers no execution tracker")]
    public static partial IGenericMessage ScheduleFailureNeedsExecutions(ILogger<T> logger);

    /// <summary>A list of actions that names one twice. A validation refusal (category 2).</summary>
    [MessageLogging(EventId = 21014, Level = LogLevel.Warning, Message = "Alert refused: actions names {action} more than once",
        ClientMessage = "actions names {action} more than once")]
    public static partial IGenericMessage AlertActionRepeated(ILogger<T> logger, string action);
}
