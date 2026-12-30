using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Data;
using Fdw.MessageLogging;
using Fdw.Messages;
using Fdw.Operations.Execution;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Messaging.Abstractions;
using Fdw.Services.Messaging.Hubs;
using Fdw.Services.Messaging.Logging;
using Fdw.SignalR;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using CmdBuilders = Fdw.Commands.Data.Extensions;
using Fdw.Conventions;
using Fdw.Commands.Data.Abstractions;

namespace Fdw.Services.Messaging;

/// <summary>
/// Default implementation of <see cref="IMessageService"/> using <see cref="IDataGateway"/>
/// for database-backed message persistence and SignalR for real-time delivery.
/// </summary>
/// <remarks>
/// It is also the source of the <c>Message</c> kind of alert (FDW-2429): a message addressed to a person is an alert they can acknowledge, snooze, silence,
/// dismiss or discard. What a person did to a message is kept by the alert action service, and a message read carries the time the caller dismissed it.
/// </remarks>
public sealed class MessageService : IMessageService, IAlertSource
{
    // The row's own name, not a store choice: this deployment has exactly one configured
    // messaging service, and every method resolves its store/path from that row rather than
    // from a value baked into this class.
    private const string MessagingServiceName = "Messaging";
    private const string MessageContainer = "Message";
    private const string RecipientContainer = "MessageRecipient";
    private const string MessagesReadPermission = "messages:read";

    private readonly ILogger<MessageService> _logger;
    private readonly IDataGatewayProvider _dataGateways;

    // Why resolved here rather than injected: the gateway is scoped and this is not, so holding one
    // would be a captive dependency. The provider is asked when a call is actually being made.
    private IDataGateway Gateway => _dataGateways.ByName(DataGatewayNames.HostServices);
    private readonly IMessagingConfigurationProvider _messaging;
    private readonly IHubContext<MessageHub, IMessageHubClient> _hubContext;
    private readonly IAuthenticationContextAccessor _authContext;
    private readonly IExecutionTenantScopes _scopes;
    private readonly AlertStore _alerts;

    /// <summary>
    /// Initializes a new instance of the <see cref="MessageService"/> class.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="dataGateways">The data gateway for message data access.</param>
    /// <param name="messaging">Resolves where this deployment keeps its messages.</param>
    /// <param name="hubContext">The strongly-typed SignalR hub context for real-time message push.</param>
    /// <param name="authContext">Supplies the caller, who is the person a message must be addressed to for its alert to be theirs.</param>
    /// <param name="scopes">Says which tenants the caller reaches, so a message is read only in a tenant they reach.</param>
    public MessageService(
        ILogger<MessageService> logger,
        IDataGatewayProvider dataGateways,
        IMessagingConfigurationProvider messaging,
        IHubContext<MessageHub, IMessageHubClient> hubContext,
        IAuthenticationContextAccessor authContext,
        IExecutionTenantScopes scopes)
    {
        _logger = logger ?? NullLogger<MessageService>.Instance;
        _dataGateways = dataGateways;
        _messaging = messaging;
        _hubContext = hubContext;
        _authContext = authContext;
        _scopes = scopes;
        _alerts = new AlertStore(_logger.ForOwner<AlertStore>(), dataGateways, messaging);
    }

    /// <summary>Resolves the store and path this deployment keeps its messages in.</summary>
    /// <remarks>
    /// Read fresh on every call rather than cached at construction: the row is ordinary
    /// configuration, and a change to it should take effect on the next request rather than
    /// require a restart. <see cref="MessagingConfigurationProvider"/> caches the underlying read
    /// at the gateway layer, so this is not a query per call.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<(string DataStoreName, string PathName)>> ResolveLocation(
        CancellationToken cancellationToken)
    {
        // Record-only: dispatch uses the messaging data store and path, not the description; it needs no DescriptionLanguage (FDW-10803). The level and caller are unchanged.
        var messaging = await _messaging.Get(MessagingServiceName, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);

        // Success with no value is its own state, not a failure to convert. Passing it up as a
        // failure would call PassUp on a SUCCESSFUL result, which throws "Cannot convert a
        // successful result without providing a value" -- so a missing Messaging row surfaced as a
        // complaint about result plumbing and said nothing about the row.
        if (messaging.IsNone)
            return Failure.From(
                MessagingLog<MessageService>.LocationNotConfigured(
                    _logger, $"no Messaging row named '{MessagingServiceName}' exists"));

        if (!messaging.HasSucceeded(out var messagingValue))
            return messaging.PassUp<(string, string)>();

        if (string.IsNullOrWhiteSpace(messagingValue!.DataStoreName) || string.IsNullOrWhiteSpace(messagingValue.PathName))
        {
            return Failure.From(
                MessagingLog<MessageService>.LocationNotConfigured(_logger, "DataStoreName or PathName is unset on the Messaging row"));
        }

        return Result<(string, string)>.Succeeded((messagingValue.DataStoreName, messagingValue.PathName));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<MessagePayload>> CreateMessage(
        CreateMessageRequest request,
        CancellationToken cancellationToken = default)
    {
        MessagingLog<MessageService>.TraceCreateMessageEntry(_logger);

        try
        {
            var location = await ResolveLocation(cancellationToken).ConfigureAwait(false);
            if (!location.HasSucceeded(out var locationValue))
                return location.PassUp<MessagePayload>();

            var messageId = Guid.NewGuid();
            var now = DateTime.UtcNow;

            var command = CmdBuilders.Insert.Into<MessageInsertRecord>(MessageContainer)
                .DataStore(locationValue.DataStoreName).Path(locationValue.PathName)
                .Value(BuildInsertRecord(request, messageId, now));

            var insertResult = await Gateway.Execute<int>(command, cancellationToken).ConfigureAwait(false);

            if (!insertResult.IsSuccess)
            {
                if (insertResult.IsCancelled)
                    return insertResult.PassUp<MessagePayload>();

                return insertResult.Messages.Count > 0
                    ? insertResult.PassUp<MessagePayload>()
                    : Failure.From(
                        MessagingLog<MessageService>.MessageCreationFailed(_logger, "Insert command failed"));
            }

            var payload = BuildMessageDto(request, messageId, now);

            // No token: the message is stored, and without its recipient row it reaches no one.
            var recipient = await InsertRecipientIfDirect(request, messageId, now, locationValue, CancellationToken.None).ConfigureAwait(false);
            await NotifyRecipientViaSignalR(payload, cancellationToken).ConfigureAwait(false);

            var recipientId = request.RecipientUserId?.ToString("D") ?? LogPlaceholders.Broadcast;
            MessagingLog<MessageService>.MessageCreated(_logger, request.Subject, recipientId);

            return Created(payload, recipient);
        }
        catch (Exception ex)
        {
            return Failure.From(
                MessagingLog<MessageService>.MessageCreationFailed(_logger, ex.Message));
        }
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<MessagePayload>>> GetMessages(
        MessageQuery query,
        CancellationToken cancellationToken = default)
    {
        MessagingLog<MessageService>.TraceGetMessagesEntry(_logger);

        if (WindowRefusal(query) is { } refusal)
        {
            return Failure.From(refusal);
        }

        try
        {
            var location = await ResolveLocation(cancellationToken).ConfigureAwait(false);
            if (!location.HasSucceeded(out var locationValue))
                return location.PassUp<IReadOnlyList<MessagePayload>>();

            var builder = ApplyFilters(
                Query.From<MessagePayload>(locationValue.DataStoreName, locationValue.PathName, MessageContainer),
                query);

            // Why the cursor row is read first: a keyset window is a predicate over the SORT KEY,
            // not over the id — "everything after (CreatedAt, Id)". The caller names a message, so
            // its own CreatedAt has to be in hand before the predicate can be written at all.
            // An absent cursor fails here rather than degrading to an unwindowed read.
            // After and Before are the two directions of one cursor; whichever the caller named is the cursor.
            var cursorId = query.After.HasValue ? query.After : query.Before;
            MessagePayload? cursor = null;

            if (cursorId.HasValue)
            {
                var cursorResult = await GetMessage(cursorId.Value, cancellationToken).ConfigureAwait(false);
                // Why Caused: the read passes up whole, so a cancel stays cancelled, never this not-found (FDW-6830).
                if (!cursorResult.HasSucceeded(out var cursorValue))
                {
                    return cursorResult.Caused(MessagingLog<MessageService>.PagingCursorNotFound(_logger, cursorId.Value.ToString("D"))).WithoutValue()
                        .PassUp<IReadOnlyList<MessagePayload>>();
                }

                cursor = cursorValue;
            }

            var result = await Gateway
                .Execute<IEnumerable<MessagePayload>>(BuildWindow(builder, query, cursor), cancellationToken)
                .ConfigureAwait(false);

            if (!result.HasSucceeded(out var resultValue))
            {
                if (result.IsCancelled)
                    return result.PassUp<IReadOnlyList<MessagePayload>>();

                return result.Messages.Count > 0
                    ? result.PassUp<IReadOnlyList<MessagePayload>>()
                    : Failure.From(
                        MessagingLog<MessageService>.MessageQueryFailed(_logger, "Query command failed"));
            }

            if (resultValue is null)
            {
                return Failure.From(
                    MessagingLog<MessageService>.MessageQueryFailed(_logger, "Query returned null value"));
            }

            // Scrollback is read backwards from the cursor so the store returns the LAST page rather
            // than the first, then flipped so callers always receive one chronological order. The
            // reversal spans at most Take rows, not the set.
            var items = query.Before.HasValue
                ? (IReadOnlyList<MessagePayload>)[.. resultValue.Reverse()]
                : [.. resultValue];

            var dismissed = await ApplyDismissals(items, cancellationToken).ConfigureAwait(false);
            if (!dismissed.IsSuccess)
                return dismissed.PassUp<IReadOnlyList<MessagePayload>>();

            var userId = query.UserId.ToString("D");
            MessagingLog<MessageService>.MessagesQueried(_logger, userId, items.Count);

            return Result<IReadOnlyList<MessagePayload>>.Succeeded(items);
        }
        catch (Exception ex)
        {
            return Failure.From(
                MessagingLog<MessageService>.MessageQueryFailed(_logger, ex.Message));
        }
    }

    // Why a query's window cannot be read, or null when it can: both cursors name a direction, and an order would name a second one.
    [ReturnsResultCodes(21003, 31003)]
    private IGenericMessage? WindowRefusal(MessageQuery query)
    {
        if (query.After.HasValue && query.Before.HasValue)
            return MessagingLog<MessageService>.PagingCursorsConflict(_logger);

        return query.NewestFirst && (query.After.HasValue || query.Before.HasValue)
            ? MessagingLog<MessageService>.PagingOrderWithCursor(_logger)
            : null;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<int>> CountMessages(
        MessageQuery query,
        CancellationToken cancellationToken = default)
    {
        MessagingLog<MessageService>.TraceGetMessagesEntry(_logger);

        try
        {
            var location = await ResolveLocation(cancellationToken).ConfigureAwait(false);
            if (!location.HasSucceeded(out var locationValue))
                return location.PassUp<int>();

            var command = ApplyFilters(
                Query.From<MessagePayload>(locationValue.DataStoreName, locationValue.PathName, MessageContainer),
                query).Build();

            var result = await Gateway.Execute<IEnumerable<MessagePayload>>(command, cancellationToken).ConfigureAwait(false);

            if (!result.HasSucceeded(out var resultValue))
            {
                if (result.IsCancelled)
                    return result.PassUp<int>();

                return result.Messages.Count > 0
                    ? result.PassUp<int>()
                    : Failure.From(MessagingLog<MessageService>.MessageQueryFailed(_logger, "Message count query failed"));
            }

            return resultValue is null
                ? Failure.From(MessagingLog<MessageService>.MessageQueryFailed(_logger, "Message count query returned null value"))
                : Result<int>.Succeeded(resultValue.Count());
        }
        catch (Exception ex)
        {
            return Failure.From(
                MessagingLog<MessageService>.MessageQueryFailed(_logger, ex.Message));
        }
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<MessagePayload>> GetMessage(
        Guid messageId,
        CancellationToken cancellationToken = default)
    {
        MessagingLog<MessageService>.TraceGetMessageEntry(_logger);

        try
        {
            var reached = await Reached(messageId, "read", cancellationToken).ConfigureAwait(false);
            if (!reached.HasSucceeded(out var reachedValue))
                return reached;

            var message = reachedValue!;
            var dismissed = await ApplyDismissals([message], cancellationToken).ConfigureAwait(false);
            if (!dismissed.IsSuccess)
                return dismissed.PassUp<MessagePayload>();

            return Result<MessagePayload>.Succeeded(message);
        }
        catch (Exception ex)
        {
            return Failure.From(
                MessagingLog<MessageService>.MessageQueryFailed(_logger, ex.Message));
        }
    }

    /// <summary>Who is asking and which tenants they reach: the person a message is addressed to, and the scope their rows are read in.</summary>
    private readonly record struct MessageCaller(Guid UserId, ExecutionTenantScope Scope);

    // The signed-in person and the tenants they reach, the way every operations read takes them (IExecutionTenantScopes.ToReachRows). A caller with no signed-in person or no tenant is
    // refused with a coded failure: there is no recipient or tenant to read a message for, and a read without them would answer every message.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<MessageCaller>> Caller(string operation, CancellationToken cancellationToken)
    {
        if (_authContext.Current is not { IsAuthenticated: true } context
            || !Guid.TryParse(context.UserId, out var userId)
            || context.ActiveTenantId is null)
            return Failure.From(MessagingLog<MessageService>.MessageCallerRequired(_logger, operation));

        var reach = await _scopes.ToReachRows(context, cancellationToken).ConfigureAwait(false);
        return reach.HasSucceeded(out var reachValue)
            ? Result<MessageCaller>.Succeeded(new MessageCaller(userId, reachValue!))
            : reach.PassUp<MessageCaller>();
    }

    // The message the caller may read, or the same failure a message that does not exist answers: one path for every by-id read and change, so a message addressed to someone
    // else, or in a tenant the caller does not reach, cannot be told from one that is not there.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<MessagePayload>> Reached(Guid messageId, string operation, CancellationToken cancellationToken)
    {
        var caller = await Caller(operation, cancellationToken).ConfigureAwait(false);
        if (!caller.HasSucceeded(out var callerValue))
            return caller.PassUp<MessagePayload>();

        var found = (await FindMessage(messageId, callerValue, cancellationToken).ConfigureAwait(false)).WhenAbsent(
            () => Failure.From(MessagingLog<MessageService>.MessageNotFound(_logger, messageId.ToString("D"))));
        if (!found.HasSucceeded(out var foundValue) || foundValue is null)
            return found.PassUp<MessagePayload>();

        return Result<MessagePayload>.Succeeded(foundValue);
    }

    // One message by its identifier that is addressed to the caller in a tenant they reach, or success with no value when there is none: the question Reached answers with a failure and
    // Find with "not found". The recipient and the tenant are written into the query, so a row the caller does not reach is never read.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<MessagePayload?>> FindMessage(Guid messageId, MessageCaller caller, CancellationToken cancellationToken)
    {
        if (caller.Scope.ReachesNothing)
            return Result<MessagePayload?>.NoValue();

        var location = await ResolveLocation(cancellationToken).ConfigureAwait(false);
        if (!location.HasSucceeded(out var locationValue))
            return location.PassUp<MessagePayload?>();

        var builder = Query.From<MessagePayload>(locationValue.DataStoreName, locationValue.PathName, MessageContainer)
            .Where(m => m.Id).Equal(messageId)
            .Where(m => m.RecipientUserId).Equal(caller.UserId);

        if (caller.Scope.TenantTerm() is { } tenant)
            builder = builder.Where(tenant.PropertyName, tenant.Operator, tenant.Value);

        var command = builder.Build();

        var result = await Gateway.Execute<IEnumerable<MessagePayload>>(command, cancellationToken)
            .ConfigureAwait(false);

        if (!result.HasSucceeded(out var resultValue))
        {
            if (result.IsCancelled)
                return result.PassUp<MessagePayload?>();

            return result.Messages.Count > 0
                ? result.PassUp<MessagePayload?>()
                : Failure.From(
                    MessagingLog<MessageService>.MessageQueryFailed(_logger, "Query command failed"));
        }

        return resultValue?.FirstOrDefault() is { } message
            ? Result<MessagePayload?>.Succeeded(message)
            : Result<MessagePayload?>.NoValue();
    }

    // The time each person dismissed their messages is the Dismiss action of the message's alert, not a column of the message: the page is given the time of
    // the Dismiss row of its recipient, and none for a message that person has not dismissed.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> ApplyDismissals(IReadOnlyList<MessagePayload> messages, CancellationToken cancellationToken)
    {
        foreach (var message in messages)
            message.DismissedAt = null;

        foreach (var person in messages.Where(m => m.RecipientUserId.HasValue).GroupBy(m => m.RecipientUserId!.Value))
        {
            var actions = await _alerts.FindActions(MessageAlert.Kind, [.. person.Select(m => m.Id)], person.Key, cancellationToken).ConfigureAwait(false);
            if (!actions.HasSucceeded(out var actionsValue))
                return actions.PassUp();

            foreach (var action in actionsValue!.Where(a => string.Equals(a.Action, MessageAlert.DismissAction, StringComparison.OrdinalIgnoreCase)))
            {
                var dismissed = person.FirstOrDefault(m => m.Id == action.AlertId);
                if (dismissed is not null)
                    dismissed.DismissedAt = action.ActedAt.UtcDateTime;
            }
        }

        return Result.Succeeded();
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<int>> GetUnreadCount(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        MessagingLog<MessageService>.TraceGetUnreadCountEntry(_logger);

        try
        {
            var location = await ResolveLocation(cancellationToken).ConfigureAwait(false);
            if (!location.HasSucceeded(out var locationValue))
                return location.PassUp<int>();

            var command = Query.From<MessagePayload>(locationValue.DataStoreName, locationValue.PathName, MessageContainer)
                .Where(m => m.RecipientUserId).Equal(userId)
                .Where(m => m.ReadAt).IsNull()
                .Build();

            var result = await Gateway.Execute<IEnumerable<MessagePayload>>(command, cancellationToken)
                .ConfigureAwait(false);

            if (!result.HasSucceeded(out var resultValue))
            {
                if (result.IsCancelled)
                    return result.PassUp<int>();

                return result.Messages.Count > 0
                    ? result.PassUp<int>()
                    : Failure.From(
                        MessagingLog<MessageService>.MessageQueryFailed(_logger, "Unread count query failed"));
            }

            if (resultValue is null)
            {
                return Failure.From(
                    MessagingLog<MessageService>.MessageQueryFailed(_logger, "Unread count query returned no rows"));
            }

            return Result<int>.Succeeded(resultValue.Count());
        }
        catch (Exception ex)
        {
            return Failure.From(
                MessagingLog<MessageService>.MessageQueryFailed(_logger, ex.Message));
        }
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> MarkDelivered(
        Guid messageId,
        CancellationToken cancellationToken = default)
    {
        MessagingLog<MessageService>.TraceMarkDeliveredEntry(_logger);

        try
        {
            var messageIdStr = messageId.ToString("D");

            var location = await ResolveLocation(cancellationToken).ConfigureAwait(false);
            if (!location.HasSucceeded(out var locationValue))
                return location.PassUp();

            var command = CmdBuilders.Update.In<MessageDeliveredUpdate>(MessageContainer)
                .DataStore(locationValue.DataStoreName).Path(locationValue.PathName)
                .Where(nameof(MessagePayload.Id), messageId)
                .Value(new MessageDeliveredUpdate
                {
                    Status = "Delivered",
                    DeliveredAt = DateTime.UtcNow,
                    ModifiedAt = DateTime.UtcNow
                });

            var result = await Gateway.Execute<int>(command, cancellationToken).ConfigureAwait(false);

            if (!result.IsSuccess)
            {
                if (result.IsCancelled)
                    return result.PassUp();

                return result.Messages.Count > 0
                    ? result.PassUp()
                    : Failure.From(
                        MessagingLog<MessageService>.MessageUpdateFailed(_logger, messageIdStr, "Update command failed"));
            }

            MessagingLog<MessageService>.MessageDelivered(_logger, messageIdStr);
            return Result.Succeeded();
        }
        catch (Exception ex)
        {
            return Failure.From(
                MessagingLog<MessageService>.MessageUpdateFailed(_logger, messageId.ToString("D"), ex.Message));
        }
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> MarkRead(
        Guid messageId,
        CancellationToken cancellationToken = default)
    {
        MessagingLog<MessageService>.TraceMarkReadEntry(_logger);

        try
        {
            var messageIdStr = messageId.ToString("D");

            var reached = await Reached(messageId, "mark read", cancellationToken).ConfigureAwait(false);
            if (!reached.IsSuccess)
                return reached.PassUp();

            var location = await ResolveLocation(cancellationToken).ConfigureAwait(false);
            if (!location.HasSucceeded(out var locationValue))
                return location.PassUp();

            var command = CmdBuilders.Update.In<MessageReadUpdate>(MessageContainer)
                .DataStore(locationValue.DataStoreName).Path(locationValue.PathName)
                .Where(nameof(MessagePayload.Id), messageId)
                .Value(new MessageReadUpdate
                {
                    Status = "Read",
                    ReadAt = DateTime.UtcNow,
                    ModifiedAt = DateTime.UtcNow
                });

            var result = await Gateway.Execute<int>(command, cancellationToken).ConfigureAwait(false);

            if (!result.IsSuccess)
            {
                if (result.IsCancelled)
                    return result.PassUp();

                return result.Messages.Count > 0
                    ? result.PassUp()
                    : Failure.From(
                        MessagingLog<MessageService>.MessageUpdateFailed(_logger, messageIdStr, "Update command failed"));
            }

            MessagingLog<MessageService>.MessageRead(_logger, messageIdStr);

            await NotifyMessageReadViaSignalR(messageId, cancellationToken).ConfigureAwait(false);

            return Result.Succeeded();
        }
        catch (Exception ex)
        {
            return Failure.From(
                MessagingLog<MessageService>.MessageUpdateFailed(_logger, messageId.ToString("D"), ex.Message));
        }
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Archive(
        Guid messageId,
        CancellationToken cancellationToken = default)
    {
        MessagingLog<MessageService>.TraceArchiveEntry(_logger);

        try
        {
            var messageIdStr = messageId.ToString("D");

            var reached = await Reached(messageId, "archive", cancellationToken).ConfigureAwait(false);
            if (!reached.IsSuccess)
                return reached.PassUp();

            var location = await ResolveLocation(cancellationToken).ConfigureAwait(false);
            if (!location.HasSucceeded(out var locationValue))
                return location.PassUp();

            var command = CmdBuilders.Update.In<MessageArchivedUpdate>(MessageContainer)
                .DataStore(locationValue.DataStoreName).Path(locationValue.PathName)
                .Where(nameof(MessagePayload.Id), messageId)
                .Value(new MessageArchivedUpdate
                {
                    Status = "Archived",
                    ArchivedAt = DateTime.UtcNow,
                    ModifiedAt = DateTime.UtcNow
                });

            var result = await Gateway.Execute<int>(command, cancellationToken).ConfigureAwait(false);

            if (!result.HasSucceeded(out var resultValue))
            {
                if (result.IsCancelled)
                    return result.PassUp();

                return result.Messages.Count > 0
                    ? result.PassUp()
                    : Failure.From(
                        MessagingLog<MessageService>.MessageUpdateFailed(_logger, messageIdStr, "Update command failed"));
            }

            if (resultValue == 0)
            {
                return Failure.From(MessagingLog<MessageService>.MessageNotFound(_logger, messageIdStr));
            }

            MessagingLog<MessageService>.MessageArchived(_logger, messageIdStr);
            return Result.Succeeded();
        }
        catch (Exception ex)
        {
            return Failure.From(
                MessagingLog<MessageService>.MessageUpdateFailed(_logger, messageId.ToString("D"), ex.Message));
        }
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> MarkAllRead(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        MessagingLog<MessageService>.TraceMarkAllReadEntry(_logger);

        try
        {
            var userIdStr = userId.ToString("D");
            var now = DateTime.UtcNow;

            var location = await ResolveLocation(cancellationToken).ConfigureAwait(false);
            if (!location.HasSucceeded(out var locationValue))
                return location.PassUp();

            var command = CmdBuilders.Update.In<MessageReadUpdate>(MessageContainer)
                .DataStore(locationValue.DataStoreName).Path(locationValue.PathName)
                .Where(nameof(MessagePayload.RecipientUserId), userId)
                .Where(nameof(MessagePayload.ReadAt), new IsNullOperator(), null)
                .Value(new MessageReadUpdate
                {
                    Status = "Read",
                    ReadAt = now,
                    ModifiedAt = now
                });

            var result = await Gateway.Execute<int>(command, cancellationToken).ConfigureAwait(false);

            if (!result.IsSuccess)
            {
                if (result.IsCancelled)
                    return result.PassUp();

                return result.Messages.Count > 0
                    ? result.PassUp()
                    : Failure.From(
                        MessagingLog<MessageService>.MessageUpdateFailed(_logger, userIdStr, "Bulk update command failed"));
            }

            MessagingLog<MessageService>.AllMessagesRead(_logger, userIdStr);
            return Result.Succeeded();
        }
        catch (Exception ex)
        {
            return Failure.From(
                MessagingLog<MessageService>.MessageQueryFailed(_logger, ex.Message));
        }
    }

    /// <inheritdoc />
    public string Kind => MessageAlert.Kind;

    /// <inheritdoc />
    // Why every action for every message: the reference default; a company's own choice of the set is read elsewhere (FDW-2430).
    public IReadOnlyList<string> OfferedActions { get; } = ["Acknowledge", "Snooze", "Silence", "Dismiss", "Discard"];

    /// <inheritdoc />
    // Why only the recipient's: an alert is shown to one person, so a message addressed to someone else, or to nobody, does not exist for the caller.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<AlertSubject?>> Find(Guid id, CancellationToken cancellationToken = default)
    {
        MessagingLog<MessageService>.TraceAlertEntry(_logger, "Find an alert of a message");

        try
        {
            if (_authContext.Current is not { IsAuthenticated: true } context || !Guid.TryParse(context.UserId, out _))
                return Failure.From(MessagingLog<MessageService>.AlertCallerRequired(_logger, "find an alert of a message"));

            // Why a right: the alert routes ask only for a signed-in person, and the message routes need messages:read.
            if (!PermissionCoverage.Covers(context.Permissions, MessagesReadPermission))
                return Result<AlertSubject?>.NoValue();

            var caller = await Caller("find an alert of a message", cancellationToken).ConfigureAwait(false);
            if (!caller.HasSucceeded(out var callerValue))
                return caller.PassUp<AlertSubject?>();

            var found = await FindMessage(id, callerValue, cancellationToken).ConfigureAwait(false);
            if (found.IsNone)
                return Result<AlertSubject?>.NoValue();
            if (!found.HasSucceeded(out var foundValue))
                return found.PassUp<AlertSubject?>();

            return Result<AlertSubject?>.Succeeded(new AlertSubject(foundValue!.Id, foundValue.TenantId));
        }
        catch (Exception ex)
        {
            return Failure.From(MessagingLog<MessageService>.MessageQueryFailed(_logger, ex.Message));
        }
    }

    /// <inheritdoc />
    // Why read after a personal action: a person who acknowledges, snoozes, silences or dismisses a message has dealt with it, so it is marked read; a message
    // already read keeps the time it was read. An action taken for everyone is not the recipient's own and leaves the message as it is.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Acted(Guid id, IAlertAction action, CancellationToken cancellationToken = default)
    {
        MessagingLog<MessageService>.TraceAlertEntry(_logger, "Act on an alert of a message");

        try
        {
            if (action.ForEveryone)
                return Result.Succeeded();

            var reached = await Reached(id, "act on an alert of", cancellationToken).ConfigureAwait(false);
            if (!reached.HasSucceeded(out var reachedValue))
                return reached.PassUp();

            var message = reachedValue!;
            return message.ReadAt is null
                ? await MarkRead(id, cancellationToken).ConfigureAwait(false)
                : Result.Succeeded();
        }
        catch (Exception ex)
        {
            return Failure.From(MessagingLog<MessageService>.MessageUpdateFailed(_logger, id.ToString("D"), ex.Message));
        }
    }

    private static MessageInsertRecord BuildInsertRecord(CreateMessageRequest request, Guid messageId, DateTime now)
    {
        return new MessageInsertRecord
        {
            Id = messageId,
            TenantId = request.TenantId,
            RecipientUserId = request.RecipientUserId,
            SenderUserId = request.SenderUserId,
            MessageType = request.MessageType,
            Severity = request.Severity,
            Subject = request.Subject,
            Body = request.Body,
            ResourceType = request.ResourceType,
            ResourceId = request.ResourceId,
            ReferenceId = request.ReferenceId,
            ActionType = request.ActionType,
            ActionUrl = request.ActionUrl,
            Status = "New",
            CreatedAt = now
        };
    }

    private static MessagePayload BuildMessageDto(CreateMessageRequest request, Guid messageId, DateTime now)
    {
        return new MessagePayload
        {
            Id = messageId,
            TenantId = request.TenantId,
            RecipientUserId = request.RecipientUserId,
            SenderUserId = request.SenderUserId,
            MessageType = request.MessageType,
            Severity = request.Severity,
            Subject = request.Subject,
            Body = request.Body,
            ResourceType = request.ResourceType,
            ResourceId = request.ResourceId,
            ReferenceId = request.ReferenceId,
            ActionType = request.ActionType,
            ActionUrl = request.ActionUrl,
            Status = "New",
            CreatedAt = now
        };
    }

    // The message is stored, so a recipient row that is not is reported beside it: a caller who sent it again would store it twice.
    [ReturnsResultCodes(91010)]
    [ReturnsCodesOfArgument(nameof(recipient))]
    private static Result<MessagePayload> Created(MessagePayload payload, Result recipient)
    {
        if (recipient.IsCancelled)
            return recipient.PassUp<MessagePayload>();

        return recipient.IsSuccess
            ? Result<MessagePayload>.Succeeded(payload)
            : Result<MessagePayload>.Succeeded(payload, [.. recipient.Messages]);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> InsertRecipientIfDirect(
        CreateMessageRequest request,
        Guid messageId,
        DateTime now,
        (string DataStoreName, string PathName) location,
        CancellationToken cancellationToken)
    {
        if (!request.RecipientUserId.HasValue)
        {
            return Result.Succeeded();
        }

        var recipientRecord = new MessageRecipientInsertRecord
        {
            Id = Guid.NewGuid(),
            MessageId = messageId,
            UserId = request.RecipientUserId.Value,
            RecipientType = "Direct",
            Status = "New",
            CreatedAt = now
        };

        var recipientCommand = CmdBuilders.Insert.Into<MessageRecipientInsertRecord>(RecipientContainer)
            .DataStore(location.DataStoreName).Path(location.PathName)
            .Value(recipientRecord);

        var recipientResult = await Gateway.Execute<int>(recipientCommand, cancellationToken).ConfigureAwait(false);
        return recipientResult.IsSuccess
            ? Result.Succeeded()
            : recipientResult.Caused(MessagingLog<MessageService>.MessageUpdateFailed(
                _logger,
                messageId.ToString("D"),
                "Failed to insert message recipient record")).PassUp();
    }

    /// <summary>
    /// Narrows a message query to the rows the caller asked for.
    /// </summary>
    /// <param name="builder">A query over the message container.</param>
    /// <param name="query">The query carrying the filters.</param>
    /// <returns>The builder with every supplied filter applied.</returns>
    /// <remarks>
    /// The recipient is always constrained; every other filter is optional and omitted when unset,
    /// so an absent filter widens the result rather than matching empty. Separate from the query
    /// method because the two together cross the FDW007 complexity threshold, and because "which
    /// rows" and "which window over them" are different jobs.
    /// </remarks>
    private static QueryCommandBuilder<MessagePayload> ApplyFilters(
        QueryCommandBuilder<MessagePayload> builder,
        MessageQuery query)
    {
        builder = builder.Where(m => m.RecipientUserId).Equal(query.UserId);

        if (query.TenantId.HasValue)
        {
            builder = builder.Where(m => m.TenantId).Equal(query.TenantId.Value);
        }

        if (!string.IsNullOrEmpty(query.MessageType))
        {
            builder = builder.Where(m => m.MessageType).Equal(query.MessageType);
        }

        if (!string.IsNullOrEmpty(query.Severity))
        {
            builder = builder.Where(m => m.Severity).Equal(query.Severity);
        }

        if (!string.IsNullOrEmpty(query.Status))
        {
            builder = builder.Where(m => m.Status).Equal(query.Status);
        }

        if (!string.IsNullOrEmpty(query.ReferenceId))
        {
            builder = builder.Where(m => m.ReferenceId).Equal(query.ReferenceId);
        }

        return builder;
    }

    /// <summary>
    /// Puts the ordering and the requested window onto the command.
    /// </summary>
    /// <param name="builder">The query with its filters already applied.</param>
    /// <param name="query">The query carrying the window.</param>
    /// <param name="cursor">The resolved cursor row, or <see langword="null"/> for offset paging.</param>
    /// <returns>The built command.</returns>
    /// <remarks>
    /// Ordering is (CreatedAt, Id): a burst written in one transaction shares a timestamp, and a tie
    /// with no second key has no defined order. Id is Guid.NewGuid() — random — so the tiebreak is
    /// stable but not insertion order; minting with Guid.CreateVersion7() would make it both.
    ///
    /// The predicate and the ORDER BY are evaluated by the SAME store, which is what makes the guid
    /// leg sound: SQL Server compares uniqueidentifier in its own byte order, not .NET's, so a
    /// window computed here and an order computed there would disagree about ties. Both sides being
    /// server-side, they cannot.
    ///
    /// Separate from the query method so neither crosses the FDW007 complexity threshold.
    /// </remarks>
    private static DataGatewayCall BuildWindow(
        QueryCommandBuilder<MessagePayload> builder,
        MessageQuery query,
        MessagePayload? cursor)
    {
        if (cursor is null)
        {
            return (query.NewestFirst
                    ? builder.OrderByDescending(m => m.CreatedAt).OrderByDescending(m => m.Id)
                    : builder.OrderBy(m => m.CreatedAt).OrderBy(m => m.Id))
                .Paging(query.Skip, query.Take)
                .Build();
        }

        // "Strictly past the cursor" in sort-key terms: a later timestamp, or the same timestamp and
        // a later id. Written as a group so it ANDs with the filters rather than replacing them.
        var forward = query.After.HasValue;

        builder = builder.BeginOrGroup();
        builder = forward
            ? builder.Where(m => m.CreatedAt).GreaterThan(cursor.CreatedAt)
            : builder.Where(m => m.CreatedAt).LessThan(cursor.CreatedAt);

        builder = builder.BeginAndGroup().Where(m => m.CreatedAt).Equal(cursor.CreatedAt);
        builder = forward
            ? builder.Where(m => m.Id).GreaterThan(cursor.Id)
            : builder.Where(m => m.Id).LessThan(cursor.Id);
        builder = builder.EndGroup().EndGroup();

        builder = forward
            ? builder.OrderBy(m => m.CreatedAt).OrderBy(m => m.Id)
            : builder.OrderByDescending(m => m.CreatedAt).OrderByDescending(m => m.Id);

        return builder.Paging(0, query.Take).Build();
    }

    private async Task NotifyRecipientViaSignalR(MessagePayload payload, CancellationToken cancellationToken)
    {
        if (!payload.RecipientUserId.HasValue)
        {
            return;
        }

        var recipientId = payload.RecipientUserId.Value.ToString("D");
        await _hubContext.Clients.Group(HubScopes.User(recipientId)).NewMessage(payload).WaitAsync(cancellationToken).ConfigureAwait(false);
        await _hubContext.Clients.Group(HubScopes.User(recipientId)).UnreadCountChanged().WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task NotifyMessageReadViaSignalR(
        Guid messageId,
        CancellationToken cancellationToken)
    {
        var messageResult = await GetMessage(messageId, cancellationToken).ConfigureAwait(false);
        if (!messageResult.HasSucceeded(out var messageValue))
        {
            // The message is marked read and the caller is told so; only the live notice is not sent.
            messageResult.LogAndEnd(reason => MessagingLog<MessageService>.MessageReadNotShown(_logger, messageId.ToString("D"), reason.Message));
            return;
        }

        if (messageValue?.RecipientUserId is not { } recipientUserId)
        {
            return;
        }

        var recipientId = recipientUserId.ToString("D");
        await _hubContext.Clients.Group(HubScopes.User(recipientId)).MessageRead(messageId).ConfigureAwait(false);
        await _hubContext.Clients.Group(HubScopes.User(recipientId)).UnreadCountChanged().ConfigureAwait(false);
    }

    /// <summary>
    /// Internal record for inserting into msg.Message table.
    /// </summary>
    private sealed class MessageInsertRecord
    {
        public Guid Id { get; set; }
        public Guid TenantId { get; set; }
        public Guid? RecipientUserId { get; set; }
        public Guid? SenderUserId { get; set; }
        public string MessageType { get; set; } = string.Empty;
        public string Severity { get; set; } = string.Empty;
        public string Subject { get; set; } = string.Empty;
        public string? Body { get; set; }
        public string? ResourceType { get; set; }
        public string? ResourceId { get; set; }
        public string? ReferenceId { get; set; }
        public string? ActionType { get; set; }
        public string? ActionUrl { get; set; }
        public string Status { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
    }

    /// <summary>
    /// Internal record for inserting into msg.MessageRecipient table.
    /// </summary>
    private sealed class MessageRecipientInsertRecord
    {
        public Guid Id { get; set; }
        public Guid MessageId { get; set; }
        public Guid UserId { get; set; }
        public string RecipientType { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
    }


    /// <summary>Update record for the Delivered transition (Status + DeliveredAt only).</summary>
    [UpdateRecord]
    private sealed class MessageDeliveredUpdate
    {
        public string? Status { get; set; }
        public DateTime? DeliveredAt { get; set; }
        public DateTime? ModifiedAt { get; set; }
    }

    /// <summary>Update record for the Read transition (Status + ReadAt only).</summary>
    [UpdateRecord]
    private sealed class MessageReadUpdate
    {
        public string? Status { get; set; }
        public DateTime? ReadAt { get; set; }
        public DateTime? ModifiedAt { get; set; }
    }

    /// <summary>Update record for the Archived transition (Status + ArchivedAt only).</summary>
    [UpdateRecord]
    private sealed class MessageArchivedUpdate
    {
        public string? Status { get; set; }
        public DateTime? ArchivedAt { get; set; }
        public DateTime? ModifiedAt { get; set; }
    }
}
