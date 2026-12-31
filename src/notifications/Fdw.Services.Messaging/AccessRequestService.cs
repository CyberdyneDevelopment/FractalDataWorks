using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Operations.Execution;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Messaging.Abstractions;
using Fdw.Services.Messaging.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using CmdBuilders = Fdw.Commands.Data.Extensions;
using Fdw.Commands.Data.Abstractions;

namespace Fdw.Services.Messaging;

/// <summary>
/// Default implementation of <see cref="IAccessRequestService"/> using <see cref="IDataGateway"/>
/// for database-backed access request persistence.
/// </summary>
public sealed class AccessRequestService : IAccessRequestService
{
    // The row's own name, not a store choice — see MessageService's identical constant.
    private const string MessagingServiceName = "Messaging";
    private const string MessageContainer = "Message";
    private const string AccessRequestContainer = "AccessRequest";

    private readonly ILogger<AccessRequestService> _logger;
    private readonly IDataGatewayProvider _dataGateways;

    // Why resolved here rather than injected: the gateway is scoped and this is not, so holding one
    // would be a captive dependency. The provider is asked when a call is actually being made.
    private IDataGateway Gateway => _dataGateways.ByName(DataGatewayNames.HostServices);
    private readonly IMessagingConfigurationProvider _messaging;
    private readonly IMessageService _messageService;
    private readonly IAuthenticationContextAccessor _authContext;
    private readonly IExecutionTenantScopes _scopes;

    /// <summary>
    /// Initializes a new instance of the <see cref="AccessRequestService"/> class.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="dataGateways">The data gateway for access request data access.</param>
    /// <param name="messaging">Resolves where this deployment keeps its messaging data.</param>
    /// <param name="messageService">The message service for creating associated messages.</param>
    /// <param name="authContext">Supplies the caller, whose tenants a request is listed or decided in.</param>
    /// <param name="scopes">Says which tenants the caller reaches, so an access request is answered only in a tenant they reach.</param>
    public AccessRequestService(
        ILogger<AccessRequestService> logger,
        IDataGatewayProvider dataGateways,
        IMessagingConfigurationProvider messaging,
        IMessageService messageService,
        IAuthenticationContextAccessor authContext,
        IExecutionTenantScopes scopes)
    {
        _logger = logger ?? NullLogger<AccessRequestService>.Instance;
        _dataGateways = dataGateways;
        _messaging = messaging;
        _messageService = messageService;
        _authContext = authContext;
        _scopes = scopes;
    }

    // The tenants the caller reaches, the way every operations read takes them (IExecutionTenantScopes.ToReachRows). A caller with no signed-in person or no tenant is refused with a
    // coded failure: there is no tenant to answer for, and an answer without one would be every tenant's.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<ExecutionTenantScope>> CallerScope(string operation, CancellationToken cancellationToken)
    {
        if (_authContext.Current is not { IsAuthenticated: true } context || context.ActiveTenantId is null)
            return Failure.From(MessagingLog<AccessRequestService>.AccessRequestCallerRequired(_logger, operation));

        return await _scopes.ToReachRows(context, cancellationToken).ConfigureAwait(false);
    }

    // The identifiers, among those asked, of the messages the caller reaches (and, when one tenant is asked for, that are in it). An access request has no tenant of its own: its tenant
    // is its message's, so this is the one place a request's tenant is read.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<HashSet<Guid>>> MessagesReached(
        IReadOnlyCollection<Guid> messageIds, ExecutionTenantScope scope, Guid? tenantId, CancellationToken cancellationToken)
    {
        if (messageIds.Count == 0 || scope.ReachesNothing)
            return Result<HashSet<Guid>>.Succeeded([]);

        var location = await ResolveLocation(cancellationToken).ConfigureAwait(false);
        if (!location.HasSucceeded(out var locationValue))
            return location.PassUp<HashSet<Guid>>();

        var builder = Query.From<MessagePayload>(locationValue.DataStoreName, locationValue.PathName, MessageContainer)
            .Where(m => m.Id).In(messageIds);

        if (tenantId is { } tenant)
            builder = builder.Where(m => m.TenantId).Equal(tenant);

        if (scope.TenantTerm() is { } reached)
            builder = builder.Where(reached.PropertyName, reached.Operator, reached.Value);

        var result = await Gateway.Execute<IEnumerable<MessagePayload>>(builder.Build(), cancellationToken).ConfigureAwait(false);
        if (result.IsCancelled) return result.PassUp<HashSet<Guid>>();

        if (!result.HasSucceeded(out var resultValue) || resultValue is null)
        {
            return result.Messages.Count > 0
                ? result.PassUp<HashSet<Guid>>()
                : Failure.From(MessagingLog<AccessRequestService>.AccessRequestFailed(_logger, "message-query", "Query command failed"));
        }

        return Result<HashSet<Guid>>.Succeeded([.. resultValue.Select(m => m.Id)]);
    }

    // The request, when its message is in a tenant the caller reaches; a request that does not exist, or is in a tenant the caller does not reach, answers the same not found.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> RequestReached(Guid requestId, string operation, CancellationToken cancellationToken)
    {
        var requestIdStr = requestId.ToString("D");
        var scope = await CallerScope(operation, cancellationToken).ConfigureAwait(false);
        if (!scope.HasSucceeded(out var scopeValue))
            return scope.PassUp();

        var location = await ResolveLocation(cancellationToken).ConfigureAwait(false);
        if (!location.HasSucceeded(out var locationValue))
            return location.PassUp();

        var command = Query.From<AccessRequestPayload>(locationValue.DataStoreName, locationValue.PathName, AccessRequestContainer)
            .Where(r => r.Id).Equal(requestId)
            .Build();

        var found = await Gateway.Execute<IEnumerable<AccessRequestPayload>>(command, cancellationToken).ConfigureAwait(false);
        if (found.IsCancelled)
            return found.WithoutValue();
        if (found.IsNone)
            return Failure.From(MessagingLog<AccessRequestService>.AccessRequestNotFound(_logger, requestIdStr));

        if (!found.IsSuccess)
        {
            return found.Messages.Count > 0
                ? found.PassUp()
                : Failure.From(MessagingLog<AccessRequestService>.AccessRequestFailed(_logger, requestIdStr, "Query command failed"));
        }

        if (found.IsCancelled) return found.WithoutValue();
        if (!found.HasSucceeded(out var foundRows) || foundRows?.FirstOrDefault() is not { } request)
            return Failure.From(MessagingLog<AccessRequestService>.AccessRequestNotFound(_logger, requestIdStr));

        var reached = await MessagesReached([request.MessageId], scopeValue!, null, cancellationToken).ConfigureAwait(false);
        if (!reached.HasSucceeded(out var reachedIds))
            return reached.PassUp();

        return reachedIds!.Contains(request.MessageId)
            ? Result.Succeeded()
            : Failure.From(MessagingLog<AccessRequestService>.AccessRequestNotFound(_logger, requestIdStr));
    }

    /// <summary>Resolves the store and path this deployment keeps its messaging data in.</summary>
    /// <remarks>Same reasoning as <c>MessageService.ResolveLocation</c> — see there.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<(string DataStoreName, string PathName)>> ResolveLocation(
        CancellationToken cancellationToken)
    {
        // Record-only: dispatch uses the messaging data store and path, not the description; it needs no DescriptionLanguage (FDW-10803). The level and caller are unchanged.
        var messaging = await _messaging.Get(MessagingServiceName, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        if (!messaging.HasSucceeded(out var messagingValue))
            return messaging.PassUp<(string, string)>();

        // Success with no value is its own state, not a failure to convert. Folding it into the
        // branch above called PassUp on a SUCCESSFUL result, which throws "Cannot convert a
        // successful result without providing a value" -- so a missing Messaging row surfaced as a
        // complaint about result plumbing and said nothing about the row.
        if (messagingValue is null)
            return Failure.From(MessagingLog<AccessRequestService>.LocationNotConfigured(
                    _logger, $"no Messaging row named '{MessagingServiceName}' exists"));

        if (string.IsNullOrWhiteSpace(messagingValue.DataStoreName) || string.IsNullOrWhiteSpace(messagingValue.PathName))
        {
            return Failure.From(MessagingLog<AccessRequestService>.LocationNotConfigured(_logger, "DataStoreName or PathName is unset on the Messaging row"));
        }

        return Result<(string, string)>.Succeeded((messagingValue.DataStoreName, messagingValue.PathName));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<AccessRequestPayload>> RequestAccess(
        CreateAccessRequest request,
        CancellationToken cancellationToken = default)
    {
        MessagingLog<AccessRequestService>.TraceRequestAccessEntry(_logger);

        try
        {
            var messageRequest = new CreateMessageRequest
            {
                TenantId = request.TenantId,
                SenderUserId = request.RequestingUserId,
                MessageType = "AccessRequest",
                Severity = "Info",
                Subject = $"Access request: {request.RequestedPermission} on {request.RequestedResource}",
                Body = request.Justification,
                ResourceType = "AccessRequest",
                ResourceId = request.RequestedResource,
                ReferenceId = request.ReferenceId
            };

            var messageResult = await _messageService.CreateMessage(messageRequest, cancellationToken)
                .ConfigureAwait(false);

            if (messageResult.IsCancelled) return messageResult.PassUp<AccessRequestPayload>();

            if (!messageResult.HasSucceeded(out var message))
            {
                return messageResult.Messages.Count > 0
                    ? messageResult.PassUp<AccessRequestPayload>()
                    : Failure.From(MessagingLog<AccessRequestService>.AccessRequestFailed(_logger, "new", "Failed to create associated message"));
            }

            var location = await ResolveLocation(cancellationToken).ConfigureAwait(false);
            if (!location.HasSucceeded(out var locationValue))
                return location.PassUp<AccessRequestPayload>();

            var accessRequestId = Guid.NewGuid();
            var now = DateTime.UtcNow;

            var insertRecord = new AccessRequestInsertRecord
            {
                Id = accessRequestId,
                MessageId = message!.Id,
                RequestedResource = request.RequestedResource,
                RequestedPermission = request.RequestedPermission,
                Justification = request.Justification,
                Status = "Pending",
                CreatedAt = now
            };

            var command = CmdBuilders.Insert.Into<AccessRequestInsertRecord>(AccessRequestContainer)
                .DataStore(locationValue.DataStoreName).Path(locationValue.PathName)
                .Value(insertRecord);

            var insertResult = await Gateway.Execute<int>(command, cancellationToken).ConfigureAwait(false);

            if (insertResult.IsCancelled) return insertResult.PassUp<AccessRequestPayload>();

            if (!insertResult.HasSucceeded(out _))
            {
                return insertResult.Messages.Count > 0
                    ? insertResult.PassUp<AccessRequestPayload>()
                    : Failure.From(MessagingLog<AccessRequestService>.AccessRequestFailed(_logger, "new", "Insert command failed"));
            }

            MessagingLog<AccessRequestService>.AccessRequestCreated(
                _logger,
                request.RequestedResource,
                request.RequestingUserId.ToString("D"));

            var dto = new AccessRequestPayload
            {
                Id = accessRequestId,
                MessageId = message!.Id,
                RequestedResource = request.RequestedResource,
                RequestedPermission = request.RequestedPermission,
                Justification = request.Justification,
                Status = "Pending",
                CreatedAt = now
            };

            return Result<AccessRequestPayload>.Succeeded(dto);
        }
        catch (Exception ex)
        {
            return Failure.From(MessagingLog<AccessRequestService>.AccessRequestFailed(_logger, "new", ex.Message));
        }
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Approve(
        Guid requestId,
        Guid reviewerUserId,
        string? notes,
        CancellationToken cancellationToken = default)
    {
        MessagingLog<AccessRequestService>.TraceApproveEntry(_logger);

        try
        {
            var requestIdStr = requestId.ToString("D");
            var reviewerIdStr = reviewerUserId.ToString("D");
            var now = DateTime.UtcNow;

            var reached = await RequestReached(requestId, "approve", cancellationToken).ConfigureAwait(false);
            if (!reached.IsSuccess)
                return reached;

            var location = await ResolveLocation(cancellationToken).ConfigureAwait(false);
            if (!location.HasSucceeded(out var locationValue))
                return location.PassUp();

            var command = CmdBuilders.Update.In<AccessRequestReviewUpdate>(AccessRequestContainer)
                .DataStore(locationValue.DataStoreName).Path(locationValue.PathName)
                .Where(nameof(AccessRequestPayload.Id), requestId)
                .Value(new AccessRequestReviewUpdate
                {
                    Status = "Approved",
                    ReviewedByUserId = reviewerUserId,
                    ReviewedAt = now,
                    ReviewNotes = notes,
                    ModifiedAt = now
                });

            var result = await Gateway.Execute<int>(command, cancellationToken).ConfigureAwait(false);

            if (result.IsCancelled) return result.WithoutValue();

            if (!result.HasSucceeded(out var resultValue))
            {
                return result.Messages.Count > 0
                    ? result.PassUp()
                    : Failure.From(MessagingLog<AccessRequestService>.AccessRequestFailed(_logger, requestIdStr, "Update command failed"));
            }

            if (resultValue == 0)
            {
                return Failure.From(MessagingLog<AccessRequestService>.AccessRequestNotFound(_logger, requestIdStr));
            }

            MessagingLog<AccessRequestService>.AccessRequestApproved(_logger, requestIdStr, reviewerIdStr);
            return Result.Succeeded();
        }
        catch (Exception ex)
        {
            return Failure.From(MessagingLog<AccessRequestService>.AccessRequestFailed(_logger, requestId.ToString("D"), ex.Message));
        }
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Deny(
        Guid requestId,
        Guid reviewerUserId,
        string? notes,
        CancellationToken cancellationToken = default)
    {
        MessagingLog<AccessRequestService>.TraceDenyEntry(_logger);

        try
        {
            var requestIdStr = requestId.ToString("D");
            var reviewerIdStr = reviewerUserId.ToString("D");
            var now = DateTime.UtcNow;

            var reached = await RequestReached(requestId, "deny", cancellationToken).ConfigureAwait(false);
            if (!reached.IsSuccess)
                return reached;

            var location = await ResolveLocation(cancellationToken).ConfigureAwait(false);
            if (!location.HasSucceeded(out var locationValue))
                return location.PassUp();

            var command = CmdBuilders.Update.In<AccessRequestReviewUpdate>(AccessRequestContainer)
                .DataStore(locationValue.DataStoreName).Path(locationValue.PathName)
                .Where(nameof(AccessRequestPayload.Id), requestId)
                .Value(new AccessRequestReviewUpdate
                {
                    Status = "Denied",
                    ReviewedByUserId = reviewerUserId,
                    ReviewedAt = now,
                    ReviewNotes = notes,
                    ModifiedAt = now
                });

            var result = await Gateway.Execute<int>(command, cancellationToken).ConfigureAwait(false);

            if (result.IsCancelled) return result.WithoutValue();

            if (!result.HasSucceeded(out var resultValue))
            {
                return result.Messages.Count > 0
                    ? result.PassUp()
                    : Failure.From(MessagingLog<AccessRequestService>.AccessRequestFailed(_logger, requestIdStr, "Update command failed"));
            }

            if (resultValue == 0)
            {
                return Failure.From(MessagingLog<AccessRequestService>.AccessRequestNotFound(_logger, requestIdStr));
            }

            MessagingLog<AccessRequestService>.AccessRequestDenied(_logger, requestIdStr, reviewerIdStr);
            return Result.Succeeded();
        }
        catch (Exception ex)
        {
            return Failure.From(MessagingLog<AccessRequestService>.AccessRequestFailed(_logger, requestId.ToString("D"), ex.Message));
        }
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<AccessRequestPayload>>> GetPending(
        Guid? tenantId,
        CancellationToken cancellationToken = default)
    {
        MessagingLog<AccessRequestService>.TraceGetPendingEntry(_logger);

        try
        {
            // A request with no tenant named is refused, never answered for every tenant.
            if (tenantId is not { } tenant)
                return Failure.From(MessagingLog<AccessRequestService>.AccessRequestCallerRequired(_logger, "list the pending requests of a tenant"));

            var scope = await CallerScope("list the pending requests of a tenant", cancellationToken).ConfigureAwait(false);
            if (!scope.HasSucceeded(out var scopeValue))
                return scope.PassUp<IReadOnlyList<AccessRequestPayload>>();

            // A tenant the caller does not reach has none to the caller, as a tenant with none.
            if (!scopeValue!.Reaches(tenant))
                return Result<IReadOnlyList<AccessRequestPayload>>.Succeeded([]);

            var location = await ResolveLocation(cancellationToken).ConfigureAwait(false);
            if (!location.HasSucceeded(out var locationValue))
                return location.PassUp<IReadOnlyList<AccessRequestPayload>>();

            var builder = Query.From<AccessRequestPayload>(locationValue.DataStoreName, locationValue.PathName, AccessRequestContainer)
                .Where(r => r.Status).Equal("Pending");

            var command = builder.Build();

            var result = await Gateway.Execute<IEnumerable<AccessRequestPayload>>(command, cancellationToken)
                .ConfigureAwait(false);

            if (result.IsCancelled) return result.PassUp<IReadOnlyList<AccessRequestPayload>>();

            if (!result.HasSucceeded(out var resultValue))
            {
                return result.Messages.Count > 0
                    ? result.PassUp<IReadOnlyList<AccessRequestPayload>>()
                    : Failure.From(MessagingLog<AccessRequestService>.AccessRequestFailed(_logger, "pending-query", "Query command failed"));
            }

            var requests = resultValue?.ToList();
            if (requests is null)
            {
                return Failure.From(MessagingLog<AccessRequestService>.AccessRequestFailed(_logger, "query", "Query returned null value"));
            }

            var reached = await MessagesReached([.. requests.Select(r => r.MessageId).Distinct()], scopeValue!, tenant, cancellationToken).ConfigureAwait(false);
            if (!reached.HasSucceeded(out var reachedIds))
                return reached.PassUp<IReadOnlyList<AccessRequestPayload>>();

            return Result<IReadOnlyList<AccessRequestPayload>>.Succeeded([.. requests.Where(r => reachedIds!.Contains(r.MessageId))]);
        }
        catch (Exception ex)
        {
            return Failure.From(MessagingLog<AccessRequestService>.AccessRequestFailed(_logger, "pending-query", ex.Message));
        }
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<AccessRequestPayload>>> GetForUser(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        MessagingLog<AccessRequestService>.TraceGetForUserEntry(_logger);

        try
        {
            var location = await ResolveLocation(cancellationToken).ConfigureAwait(false);
            if (!location.HasSucceeded(out var locationValue))
                return location.PassUp<IReadOnlyList<AccessRequestPayload>>();

            var messageCommand = Query.From<MessagePayload>(locationValue.DataStoreName, locationValue.PathName, MessageContainer)
                .Where(m => m.SenderUserId).Equal(userId)
                .Where(m => m.MessageType).Equal("AccessRequest")
                .Build();

            var messageResult = await Gateway.Execute<IEnumerable<MessagePayload>>(messageCommand, cancellationToken)
                .ConfigureAwait(false);

            if (!messageResult.HasSucceeded(out var message))
            {
                return messageResult.PassUp<IReadOnlyList<AccessRequestPayload>>();
            }

            var messageIds = message?.Select(m => m.Id).ToList();
            if (messageIds is null || messageIds.Count == 0)
            {
                return Result<IReadOnlyList<AccessRequestPayload>>.Succeeded(Array.Empty<AccessRequestPayload>());
            }

            var requests = new List<AccessRequestPayload>();
            foreach (var messageId in messageIds)
            {
                var arCommand = Query.From<AccessRequestPayload>(locationValue.DataStoreName, locationValue.PathName, AccessRequestContainer)
                    .Where(r => r.MessageId).Equal(messageId)
                    .Build();

                var arResult = await Gateway.Execute<IEnumerable<AccessRequestPayload>>(arCommand, cancellationToken)
                    .ConfigureAwait(false);

                if (!arResult.HasSucceeded(out var ar))
                {
                    return arResult.PassUp<IReadOnlyList<AccessRequestPayload>>();
                }

                if (ar is not null)
                {
                    requests.AddRange(ar);
                }
            }

            return Result<IReadOnlyList<AccessRequestPayload>>.Succeeded(requests);
        }
        catch (Exception ex)
        {
            return Failure.From(MessagingLog<AccessRequestService>.AccessRequestFailed(_logger, userId.ToString("D"), ex.Message));
        }
    }

    /// <summary>
    /// Internal record for inserting into msg.AccessRequest table.
    /// </summary>
    private sealed class AccessRequestInsertRecord
    {
        public Guid Id { get; set; }
        public Guid MessageId { get; set; }
        public string RequestedResource { get; set; } = string.Empty;
        public string RequestedPermission { get; set; } = string.Empty;
        public string? Justification { get; set; }
        public string Status { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
    }

    /// <summary>
    /// Internal record for updating access request review fields.
    /// </summary>
    [UpdateRecord]
    private sealed class AccessRequestReviewUpdate
    {
        public string? Status { get; set; }
        public Guid? ReviewedByUserId { get; set; }
        public DateTime? ReviewedAt { get; set; }
        public string? ReviewNotes { get; set; }
        public DateTime? ModifiedAt { get; set; }
    }
}
