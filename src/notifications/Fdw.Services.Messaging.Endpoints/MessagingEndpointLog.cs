using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Messaging.Endpoints;

/// <summary>
/// MessageLogging for messaging endpoint operations.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("ENDPOINTS7")]
public static partial class MessagingEndpointLog<T>
{
    // ═══════════════════════════════════════════════════════════════════════════
    // Message read operations
    // ═══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Logged at Trace level when listing messages for a user.
    /// </summary>
    [MessageLogging(EventId = 11000, Level = LogLevel.Trace, Message = "Listing messages for user '{userId}'")]
    public static partial IGenericMessage ListingMessages(ILogger<T> logger, string userId);

    /// <summary>
    /// Logged at Information level when messages are listed.
    /// </summary>
    [MessageLogging(EventId = 11001, Level = LogLevel.Information, Message = "Found {count} messages for user '{userId}'")]
    public static partial IGenericMessage MessagesListed(ILogger<T> logger, int count, string userId);

    /// <summary>
    /// Logged at Error level when listing messages fails.
    /// </summary>
    [MessageLogging(EventId = 71000, Level = LogLevel.Error, Message = "Failed to list messages for user '{userId}': {reason}")]
    public static partial IGenericMessage MessageListFailed(ILogger<T> logger, string userId, string? reason);

    /// <summary>
    /// Logged at Trace level when fetching a message by ID.
    /// </summary>
    [MessageLogging(EventId = 11002, Level = LogLevel.Trace, Message = "Fetching message '{messageId}'")]
    public static partial IGenericMessage FetchingMessage(ILogger<T> logger, string messageId);

    /// <summary>
    /// Logged at Information level when a message is retrieved.
    /// </summary>
    [MessageLogging(EventId = 11003, Level = LogLevel.Information, Message = "Message '{messageId}' retrieved")]
    public static partial IGenericMessage MessageRetrieved(ILogger<T> logger, string messageId);

    /// <summary>
    /// Logged at Warning level when a message is not found.
    /// </summary>
    [MessageLogging(EventId = 71001, Level = LogLevel.Warning, Message = "Failed to fetch message '{messageId}': {reason}")]
    public static partial IGenericMessage MessageFetchFailed(ILogger<T> logger, string messageId, string reason);

    /// <summary>
    /// Logged at Trace level when getting unread count.
    /// </summary>
    [MessageLogging(EventId = 11004, Level = LogLevel.Trace, Message = "Getting unread count for user '{userId}'")]
    public static partial IGenericMessage GettingUnreadCount(ILogger<T> logger, string userId);

    /// <summary>
    /// Logged at Information level when unread count is retrieved.
    /// </summary>
    [MessageLogging(EventId = 11005, Level = LogLevel.Information, Message = "Unread count for user '{userId}': {count}")]
    public static partial IGenericMessage UnreadCountRetrieved(ILogger<T> logger, string userId, int count);

    /// <summary>
    /// Logged at Error level when getting unread count fails.
    /// </summary>
    [MessageLogging(EventId = 71002, Level = LogLevel.Error, Message = "Failed to get unread count for user '{userId}': {reason}")]
    public static partial IGenericMessage UnreadCountFailed(ILogger<T> logger, string userId, string reason);

    // ═══════════════════════════════════════════════════════════════════════════
    // Message state transitions
    // ═══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Logged at Trace level when marking a message as read.
    /// </summary>
    [MessageLogging(EventId = 11006, Level = LogLevel.Trace, Message = "Marking message '{messageId}' as read")]
    public static partial IGenericMessage MarkingMessageRead(ILogger<T> logger, string messageId);

    /// <summary>
    /// Logged at Information level when a message is marked as read.
    /// </summary>
    [MessageLogging(EventId = 11007, Level = LogLevel.Information, Message = "Message '{messageId}' marked as read")]
    public static partial IGenericMessage MessageMarkedRead(ILogger<T> logger, string messageId);

    /// <summary>
    /// Logged at Error level when marking a message as read fails.
    /// </summary>
    [MessageLogging(EventId = 71003, Level = LogLevel.Error, Message = "Failed to mark message '{messageId}' as read: {reason}")]
    public static partial IGenericMessage MarkReadFailed(ILogger<T> logger, string messageId, string reason);

    /// <summary>
    /// Logged at Trace level when dismissing a message.
    /// </summary>
    [MessageLogging(EventId = 11008, Level = LogLevel.Trace, Message = "Dismissing message '{messageId}'")]
    public static partial IGenericMessage DismissingMessage(ILogger<T> logger, string messageId);

    /// <summary>
    /// Logged at Information level when a message is dismissed.
    /// </summary>
    [MessageLogging(EventId = 11009, Level = LogLevel.Information, Message = "Message '{messageId}' dismissed")]
    public static partial IGenericMessage MessageDismissed(ILogger<T> logger, string messageId);

    /// <summary>
    /// Logged at Trace level when archiving a message.
    /// </summary>
    [MessageLogging(EventId = 11010, Level = LogLevel.Trace, Message = "Archiving message '{messageId}'")]
    public static partial IGenericMessage ArchivingMessage(ILogger<T> logger, string messageId);

    /// <summary>
    /// Logged at Information level when a message is archived.
    /// </summary>
    [MessageLogging(EventId = 11011, Level = LogLevel.Information, Message = "Message '{messageId}' archived")]
    public static partial IGenericMessage MessageArchived(ILogger<T> logger, string messageId);

    /// <summary>
    /// Logged at Error level when archiving a message fails.
    /// </summary>
    [MessageLogging(EventId = 71005, Level = LogLevel.Error, Message = "Failed to archive message '{messageId}': {reason}")]
    public static partial IGenericMessage ArchiveFailed(ILogger<T> logger, string messageId, string reason);

    /// <summary>
    /// Logged at Trace level when marking all messages as read.
    /// </summary>
    [MessageLogging(EventId = 11012, Level = LogLevel.Trace, Message = "Marking all messages as read for user '{userId}'")]
    public static partial IGenericMessage MarkingAllRead(ILogger<T> logger, string userId);

    // ═══════════════════════════════════════════════════════════════════════════
    // Mark all read continued + Access requests
    // ═══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Logged at Information level when all messages are marked as read.
    /// </summary>
    [MessageLogging(EventId = 11013, Level = LogLevel.Information, Message = "All messages marked as read for user '{userId}'")]
    public static partial IGenericMessage AllMessagesMarkedRead(ILogger<T> logger, string userId);

    /// <summary>
    /// Logged at Error level when marking all messages as read fails.
    /// </summary>
    [MessageLogging(EventId = 71006, Level = LogLevel.Error, Message = "Failed to mark all messages as read for user '{userId}': {reason}")]
    public static partial IGenericMessage MarkAllReadFailed(ILogger<T> logger, string userId, string reason);

    /// <summary>
    /// Logged at Trace level when creating an access request.
    /// </summary>
    [MessageLogging(EventId = 11014, Level = LogLevel.Trace, Message = "Creating access request for resource '{resource}' permission '{permission}'")]
    public static partial IGenericMessage CreatingAccessRequest(ILogger<T> logger, string resource, string permission);

    /// <summary>
    /// Logged at Information level when an access request is created.
    /// </summary>
    [MessageLogging(EventId = 11015, Level = LogLevel.Information, Message = "Access request created with id '{requestId}'")]
    public static partial IGenericMessage AccessRequestCreated(ILogger<T> logger, string requestId);

    /// <summary>
    /// Logged at Error level when creating an access request fails.
    /// </summary>
    [MessageLogging(EventId = 71007, Level = LogLevel.Error, Message = "Failed to create access request: {reason}")]
    public static partial IGenericMessage AccessRequestCreateFailed(ILogger<T> logger, string reason);

    /// <summary>
    /// Logged at Trace level when listing access requests.
    /// </summary>
    [MessageLogging(EventId = 11016, Level = LogLevel.Trace, Message = "Listing access requests for user '{userId}'")]
    public static partial IGenericMessage ListingAccessRequests(ILogger<T> logger, string userId);

    /// <summary>
    /// Logged at Information level when access requests are listed.
    /// </summary>
    [MessageLogging(EventId = 11017, Level = LogLevel.Information, Message = "Found {count} access requests")]
    public static partial IGenericMessage AccessRequestsListed(ILogger<T> logger, int count);

    /// <summary>
    /// Logged at Error level when listing access requests fails.
    /// </summary>
    [MessageLogging(EventId = 71008, Level = LogLevel.Error, Message = "Failed to list access requests: {reason}")]
    public static partial IGenericMessage AccessRequestListFailed(ILogger<T> logger, string reason);

    /// <summary>
    /// Logged at Trace level when approving an access request.
    /// </summary>
    [MessageLogging(EventId = 11018, Level = LogLevel.Trace, Message = "Approving access request '{requestId}'")]
    public static partial IGenericMessage ApprovingAccessRequest(ILogger<T> logger, string requestId);

    /// <summary>
    /// Logged at Information level when an access request is approved.
    /// </summary>
    [MessageLogging(EventId = 11019, Level = LogLevel.Information, Message = "Access request '{requestId}' approved")]
    public static partial IGenericMessage AccessRequestApproved(ILogger<T> logger, string requestId);

    /// <summary>
    /// Logged at Error level when approving an access request fails.
    /// </summary>
    [MessageLogging(EventId = 71009, Level = LogLevel.Error, Message = "Failed to approve access request '{requestId}': {reason}")]
    public static partial IGenericMessage AccessRequestApproveFailed(ILogger<T> logger, string requestId, string reason);

    /// <summary>
    /// Logged at Trace level when denying an access request.
    /// </summary>
    [MessageLogging(EventId = 11020, Level = LogLevel.Trace, Message = "Denying access request '{requestId}'")]
    public static partial IGenericMessage DenyingAccessRequest(ILogger<T> logger, string requestId);

    /// <summary>
    /// Logged at Information level when an access request is denied.
    /// </summary>
    [MessageLogging(EventId = 11021, Level = LogLevel.Information, Message = "Access request '{requestId}' denied")]
    public static partial IGenericMessage AccessRequestDenied(ILogger<T> logger, string requestId);

    /// <summary>
    /// Logged at Error level when denying an access request fails.
    /// </summary>
    [MessageLogging(EventId = 71010, Level = LogLevel.Error, Message = "Failed to deny access request '{requestId}': {reason}")]
    public static partial IGenericMessage AccessRequestDenyFailed(ILogger<T> logger, string requestId, string reason);

    // ═══════════════════════════════════════════════════════════════════════════
    // Conversation send operations
    // ═══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Logged at Trace level when sending a message into a conversation thread.
    /// </summary>
    [MessageLogging(EventId = 11022, Level = LogLevel.Trace, Message = "Sending message into thread '{referenceId}'")]
    public static partial IGenericMessage SendingMessage(ILogger<T> logger, string referenceId);

    /// <summary>
    /// Logged at Information level when a message was sent into a conversation thread.
    /// </summary>
    [MessageLogging(EventId = 11023, Level = LogLevel.Information, Message = "Message '{messageId}' sent into thread '{referenceId}'")]
    public static partial IGenericMessage MessageSent(ILogger<T> logger, string messageId, string referenceId);

    /// <summary>
    /// Logged at Error level when sending a message into a conversation thread fails.
    /// </summary>
    [MessageLogging(EventId = 71011, Level = LogLevel.Error, Message = "Failed to send message into thread '{referenceId}': {reason}")]
    public static partial IGenericMessage MessageSendFailed(ILogger<T> logger, string referenceId, string reason);

    /// <summary>
    /// Logged at Warning level when a send is refused for carrying no thread reference.
    /// </summary>
    [MessageLogging(EventId = 21025, Level = LogLevel.Warning, Message = "Refused send with no ReferenceId — the thread is not identified", ClientMessage = "A reference id is required to identify the thread")]
    public static partial IGenericMessage ReferenceIdMissing(ILogger<T> logger);

    /// <summary>
    /// Logged at Warning level when a send is refused for carrying no subject.
    /// </summary>
    [MessageLogging(EventId = 21026, Level = LogLevel.Warning, Message = "Refused send into thread '{referenceId}' with no subject", ClientMessage = "A subject is required to send a message")]
    public static partial IGenericMessage SubjectMissing(ILogger<T> logger, string referenceId);

    /// <summary>
    /// Logged at Warning level when a send is refused because the declared message type is not a
    /// conversation type.
    /// </summary>
    [MessageLogging(EventId = 21027, Level = LogLevel.Warning, Message = "Refused message type '{messageType}' — not a conversation type", ClientMessage = "'{messageType}' is not a conversation message type")]
    public static partial IGenericMessage MessageTypeRefused(ILogger<T> logger, string messageType);

    /// <summary>
    /// Logged at Warning level when user identity claim is not found.
    /// </summary>
    [MessageLogging(EventId = 51000, Level = LogLevel.Warning, Message = "User identity claim not found in request")]
    public static partial IGenericMessage UserClaimNotFound(ILogger<T> logger);

    /// <summary>
    /// Logged at Error level when a messaging endpoint encounters an exception.
    /// </summary>
    [MessageLogging(EventId = 91000, Level = LogLevel.Error, Message = "Messaging endpoint exception during '{operation}'")]
    public static partial IGenericMessage MessagingException(ILogger<T> logger, Exception ex, string operation);

    /// <summary>
    /// Logged at Trace level when a UI comment endpoint is entered.
    /// </summary>
    [MessageLogging(EventId = 11024, Level = LogLevel.Trace, Message = "UI comment endpoint '{operation}'")]
    public static partial IGenericMessage TraceUiFeedbackEndpoint(ILogger<T> logger, string operation);

    /// <summary>
    /// Logged at Warning level when a list of UI comments is asked to sort by something other than urgency. A validation refusal (category 2), answered with a
    /// client error that names the one order there is.
    /// </summary>
    [MessageLogging(EventId = 21000, Level = LogLevel.Warning, Message = "Refused UI comment list sorted by '{sort}'; only 'urgency' is a sort",
        ClientMessage = "sort '{sort}' is not a sort; send urgency, or leave it out for newest first")]
    public static partial IGenericMessage UiFeedbackSortUnknown(ILogger<T> logger, string sort);

    /// <summary>
    /// Logged at Trace level when an alert endpoint is entered.
    /// </summary>
    [MessageLogging(EventId = 11044, Level = LogLevel.Trace, Message = "Alert endpoint '{operation}'")]
    public static partial IGenericMessage TraceAlertEndpoint(ILogger<T> logger, string operation);

    /// <summary>
    /// Logged at Warning level when an alert is named in a way that is not <c>kind:id</c> with a GUID id. A validation refusal (category 2), answered with a client
    /// error that says how to write it.
    /// </summary>
    [MessageLogging(EventId = 21020, Level = LogLevel.Warning, Message = "Refused alert '{alert}'; an alert is written kind:id with a GUID id",
        ClientMessage = "alert '{alert}' is not written kind:id with a GUID id")]
    public static partial IGenericMessage AlertWrittenWrong(ILogger<T> logger, string alert);

    /// <summary>
    /// Logged at Error level when a list asked to answer its rows' alert fields is not a list with an items array. An internal failure (category 9).
    /// </summary>
    [MessageLogging(EventId = 91020, Level = LogLevel.Error, Message = "A list asked for the alert fields of kind {kind} is not an object with an items array")]
    public static partial IGenericMessage AlertListNotAList(ILogger<T> logger, string kind);

    /// <summary>
    /// Logged at Error level when a list asked to answer its rows' alert fields is not JSON at all, with the parser's exception (FDW-5189). An internal
    /// failure (category 9).
    /// </summary>
    [MessageLogging(EventId = 91034, Level = LogLevel.Error, Message = "A list asked for the alert fields of kind {kind} is not JSON")]
    public static partial IGenericMessage AlertListNotJson(ILogger<T> logger, Exception ex, string kind);

    /// <summary>
    /// Logged at Error level when a row of a list asked to answer its alert fields has no identifier. An internal failure (category 9).
    /// </summary>
    [MessageLogging(EventId = 91021, Level = LogLevel.Error, Message = "A row of a list asked for the alert fields of kind {kind} has no GUID identifier")]
    public static partial IGenericMessage AlertListRowWithoutId(ILogger<T> logger, string kind);

    /// <summary>
    /// Logged at Warning level when a question about alerts names none. A validation refusal (category 2).
    /// </summary>
    [MessageLogging(EventId = 21021, Level = LogLevel.Warning, Message = "Refused a question about alerts that names none",
        ClientMessage = "alert must name at least one alert, written kind:id")]
    public static partial IGenericMessage AlertNamesNone(ILogger<T> logger);

    /// <summary>
    /// Refused a message list that asked for an order that is not newest or oldest. A validation refusal (category 2).
    /// </summary>
    [MessageLogging(EventId = 21022, Level = LogLevel.Warning, Message = "Refused a message list with the order '{order}'",
        ClientMessage = "The order '{order}' is not one of newest, oldest")]
    public static partial IGenericMessage OrderUnknown(ILogger<T> logger, string order);

    /// <summary>Logs that the request failed: Tenant context required.</summary>
    [MessageLogging(EventId = 21023, Level = LogLevel.Warning, Message = "Tenant context required", ClientMessage = "Tenant context required")]
    public static partial IGenericMessage CreateAccessRequestTenantContextRequired(ILogger<T> logger);

    /// <summary>Logs that the request failed: Tenant context required.</summary>
    [MessageLogging(EventId = 21024, Level = LogLevel.Warning, Message = "Tenant context required", ClientMessage = "Tenant context required")]
    public static partial IGenericMessage SendMessageTenantContextRequired(ILogger<T> logger);

    /// <summary>Logs that The request to list access requests was refused: the caller is not signed in.</summary>
    [MessageLogging(EventId = 51004, Level = LogLevel.Warning, Message = "The request to list access requests was refused: the caller is not signed in", ClientMessage = "You must be signed in to list access requests")]
    public static partial IGenericMessage ListAccessRequestsNotSignedIn(ILogger<T> logger);

    /// <summary>Logs that The request to mark all read was refused: the caller is not signed in.</summary>
    [MessageLogging(EventId = 51005, Level = LogLevel.Warning, Message = "The request to mark all read was refused: the caller is not signed in", ClientMessage = "You must be signed in to mark all read")]
    public static partial IGenericMessage MarkAllReadNotSignedIn(ILogger<T> logger);

    /// <summary>Logs that The request to create access request was refused: the caller is not signed in.</summary>
    [MessageLogging(EventId = 51006, Level = LogLevel.Warning, Message = "The request to create access request was refused: the caller is not signed in", ClientMessage = "You must be signed in to create access request")]
    public static partial IGenericMessage CreateAccessRequestNotSignedIn(ILogger<T> logger);

    /// <summary>Logs that The request to get unread count was refused: the caller is not signed in.</summary>
    [MessageLogging(EventId = 51007, Level = LogLevel.Warning, Message = "The request to get unread count was refused: the caller is not signed in", ClientMessage = "You must be signed in to get unread count")]
    public static partial IGenericMessage GetUnreadCountNotSignedIn(ILogger<T> logger);

    /// <summary>Logs that The request to list messages was refused: the caller is not signed in.</summary>
    [MessageLogging(EventId = 51008, Level = LogLevel.Warning, Message = "The request to list messages was refused: the caller is not signed in", ClientMessage = "You must be signed in to list messages")]
    public static partial IGenericMessage ListMessagesNotSignedIn(ILogger<T> logger);

    /// <summary>Logs that The request to deny access request was refused: the caller is not signed in.</summary>
    [MessageLogging(EventId = 51009, Level = LogLevel.Warning, Message = "The request to deny access request was refused: the caller is not signed in", ClientMessage = "You must be signed in to deny access request")]
    public static partial IGenericMessage DenyAccessRequestNotSignedIn(ILogger<T> logger);

    /// <summary>Logs that The request to send message was refused: the caller is not signed in.</summary>
    [MessageLogging(EventId = 51010, Level = LogLevel.Warning, Message = "The request to send message was refused: the caller is not signed in", ClientMessage = "You must be signed in to send message")]
    public static partial IGenericMessage SendMessageNotSignedIn(ILogger<T> logger);

    /// <summary>Logs that The request to approve access request was refused: the caller is not signed in.</summary>
    [MessageLogging(EventId = 51011, Level = LogLevel.Warning, Message = "The request to approve access request was refused: the caller is not signed in", ClientMessage = "You must be signed in to approve access request")]
    public static partial IGenericMessage ApproveAccessRequestNotSignedIn(ILogger<T> logger);

    /// <summary>Logs that Message was not found, or is not visible to the caller.</summary>
    [MessageLogging(EventId = 30001, Level = LogLevel.Warning, Message = "Message was not found, or is not visible to the caller", ClientMessage = "Message was not found")]
    public static partial IGenericMessage GetMessageNotFound(ILogger<T> logger);

    /// <summary>Logs that Access request was not found, or is not visible to the caller.</summary>
    [MessageLogging(EventId = 30002, Level = LogLevel.Warning, Message = "Access request was not found, or is not visible to the caller", ClientMessage = "Access request was not found")]
    public static partial IGenericMessage DenyAccessRequestNotFound(ILogger<T> logger);

    /// <summary>Logs that Access request was not found, or is not visible to the caller.</summary>
    [MessageLogging(EventId = 30003, Level = LogLevel.Warning, Message = "Access request was not found, or is not visible to the caller", ClientMessage = "Access request was not found")]
    public static partial IGenericMessage ApproveAccessRequestNotFound(ILogger<T> logger);

    /// <summary>Logs that dismiss message failed unexpectedly.</summary>
    [MessageLogging(EventId = 91022, Level = LogLevel.Error, Message = "Dismiss message failed unexpectedly", ClientMessage = "Dismiss message failed unexpectedly")]
    public static partial IGenericMessage DismissMessageFaulted(ILogger<T> logger);

    /// <summary>Logs that deny access request failed unexpectedly.</summary>
    [MessageLogging(EventId = 91023, Level = LogLevel.Error, Message = "Deny access request failed unexpectedly", ClientMessage = "Deny access request failed unexpectedly")]
    public static partial IGenericMessage DenyAccessRequestFaulted(ILogger<T> logger);

    /// <summary>Logs that approve access request failed unexpectedly.</summary>
    [MessageLogging(EventId = 91024, Level = LogLevel.Error, Message = "Approve access request failed unexpectedly", ClientMessage = "Approve access request failed unexpectedly")]
    public static partial IGenericMessage ApproveAccessRequestFaulted(ILogger<T> logger);

    /// <summary>Logs that get unread count failed unexpectedly.</summary>
    [MessageLogging(EventId = 91025, Level = LogLevel.Error, Message = "Get unread count failed unexpectedly", ClientMessage = "Get unread count failed unexpectedly")]
    public static partial IGenericMessage GetUnreadCountFaulted(ILogger<T> logger);

    /// <summary>Logs that mark message read failed unexpectedly.</summary>
    [MessageLogging(EventId = 91026, Level = LogLevel.Error, Message = "Mark message read failed unexpectedly", ClientMessage = "Mark message read failed unexpectedly")]
    public static partial IGenericMessage MarkMessageReadFaulted(ILogger<T> logger);

    /// <summary>Logs that archive message failed unexpectedly.</summary>
    [MessageLogging(EventId = 91027, Level = LogLevel.Error, Message = "Archive message failed unexpectedly", ClientMessage = "Archive message failed unexpectedly")]
    public static partial IGenericMessage ArchiveMessageFaulted(ILogger<T> logger);

    /// <summary>Logs that list messages failed unexpectedly.</summary>
    [MessageLogging(EventId = 91028, Level = LogLevel.Error, Message = "List messages failed unexpectedly", ClientMessage = "List messages failed unexpectedly")]
    public static partial IGenericMessage ListMessagesFaulted(ILogger<T> logger);

    /// <summary>Logs that get message failed unexpectedly.</summary>
    [MessageLogging(EventId = 91029, Level = LogLevel.Error, Message = "Get message failed unexpectedly", ClientMessage = "Get message failed unexpectedly")]
    public static partial IGenericMessage GetMessageFaulted(ILogger<T> logger);

    /// <summary>Logs that send message failed unexpectedly.</summary>
    [MessageLogging(EventId = 91030, Level = LogLevel.Error, Message = "Send message failed unexpectedly", ClientMessage = "Send message failed unexpectedly")]
    public static partial IGenericMessage SendMessageFaulted(ILogger<T> logger);

    /// <summary>Logs that create access request failed unexpectedly.</summary>
    [MessageLogging(EventId = 91031, Level = LogLevel.Error, Message = "Create access request failed unexpectedly", ClientMessage = "Create access request failed unexpectedly")]
    public static partial IGenericMessage CreateAccessRequestFaulted(ILogger<T> logger);

    /// <summary>Logs that list access requests failed unexpectedly.</summary>
    [MessageLogging(EventId = 91032, Level = LogLevel.Error, Message = "List access requests failed unexpectedly", ClientMessage = "List access requests failed unexpectedly")]
    public static partial IGenericMessage ListAccessRequestsFaulted(ILogger<T> logger);

    /// <summary>Logs that mark all read failed unexpectedly.</summary>
    [MessageLogging(EventId = 91033, Level = LogLevel.Error, Message = "Mark all read failed unexpectedly", ClientMessage = "Mark all read failed unexpectedly")]
    public static partial IGenericMessage MarkAllReadFaulted(ILogger<T> logger);
}
