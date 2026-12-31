using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Results;
using Fdw.Services.Messaging.Endpoints.Models;
using Fdw.Web.RestEndpoints.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Fdw.Claims.Abstractions;
using Fdw.Web.RestEndpoints.ErrorMapping;

namespace Fdw.Services.Messaging.Endpoints;

/// <summary>
/// Abstract base class for listing messages for the current user (GET /messages).
/// </summary>
public abstract class ListMessagesEndpointBase : Endpoint<ListMessagesRequest, PaginatedResponse<MessagePayload>>
{
    private readonly IMessageService _messageService;
    private readonly ILogger<ListMessagesEndpointBase> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="ListMessagesEndpointBase"/> class.
    /// </summary>
    /// <param name="messageService">The message service.</param>
    /// <param name="logger">The logger.</param>
    protected ListMessagesEndpointBase(
        IMessageService messageService,
        ILogger<ListMessagesEndpointBase> logger)
    {
        _messageService = messageService;
        _logger = logger;
    }

    /// <summary>
    /// Gets the message service.
    /// </summary>
    protected IMessageService MessageService => _messageService;

    /// <summary>
    /// Gets the logger.
    /// </summary>
    protected ILogger EndpointLogger => _logger;

    /// <inheritdoc/>
    public override void Configure()
    {
        Get("/messages");
        Policies("messages:read");
        Summary(s => s.Summary = "List messages for the current user");
        ConfigureEndpoint();
    }

    /// <summary>
    /// Additional endpoint-specific configuration. Override for custom setup.
    /// </summary>
    protected virtual void ConfigureEndpoint()
    {
    }

    // The order of an offset window; absent keeps the oldest-first order the list has always had, anything else but the two names is refused.
    [ReturnsResultCodes(21022)]
    private Result<bool> NewestFirst(string? order)
    {
        if (string.IsNullOrEmpty(order) || string.Equals(order, "oldest", StringComparison.OrdinalIgnoreCase))
            return Result<bool>.Succeeded(false);

        return string.Equals(order, "newest", StringComparison.OrdinalIgnoreCase)
            ? Result<bool>.Succeeded(true)
            : Failure.From(MessagingEndpointLog<ListMessagesEndpointBase>.OrderUnknown(_logger, order));
    }

    /// <inheritdoc/>
    public override async Task HandleAsync(ListMessagesRequest req, CancellationToken ct)
    {
                if (!CallerClaims.TryGetUserId(HttpContext.User, out var userId))
        {
            MessagingEndpointLog<ListMessagesEndpointBase>.UserClaimNotFound(_logger);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(MessagingEndpointLog<ListMessagesEndpointBase>.ListMessagesNotSignedIn(_logger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        MessagingEndpointLog<ListMessagesEndpointBase>.ListingMessages(_logger, userId.ToString());

        var order = NewestFirst(req.Order);
        if (!order.HasSucceeded(out var orderValue))
        {
            await Send.ResultAsync(MessagingFailures.Of(order.PassUp(), HttpContext)).ConfigureAwait(false);
            return;
        }

        var query = new MessageQuery
        {
            UserId = userId,
            MessageType = req.MessageType,
            Severity = req.Severity,
            Status = req.Status,
            ReferenceId = req.ReferenceId,
            After = req.After,
            Before = req.Before,
            Skip = req.Skip,
            Take = req.Take > 0 ? req.Take : 50,
            NewestFirst = orderValue
        };

        await SendPage(query, ct).ConfigureAwait(false);
    }

    // The window the query asks for with the count of everything the filters match, as the page envelope; a refusal answers its own status.
    private async Task SendPage(MessageQuery query, CancellationToken ct)
    {
        var userId = query.UserId.ToString();
        try
        {
            var result = await _messageService.GetMessages(query, ct).ConfigureAwait(false);
            var counted = result.IsSuccess
                ? await _messageService.CountMessages(query, ct).ConfigureAwait(false)
                : result.PassUp<int>();

            if (!result.HasSucceeded(out var resultValue) || !counted.HasSucceeded(out var countedValue) || resultValue is not { } page)
            {
                Result failed = result.IsSuccess ? counted.PassUp() : result.PassUp();
                MessagingEndpointLog<ListMessagesEndpointBase>.MessageListFailed(_logger, userId, failed.CurrentMessage);
                await Send.ResultAsync(MessagingFailures.Of(failed, HttpContext)).ConfigureAwait(false);
                return;
            }

            MessagingEndpointLog<ListMessagesEndpointBase>.MessagesListed(_logger, page.Count, userId);
            await Send.OkAsync(PaginatedResponse<MessagePayload>.Create(page, query.Skip, query.Take, countedValue), ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            MessagingEndpointLog<ListMessagesEndpointBase>.MessagingException(_logger, ex, "list-messages");
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(MessagingEndpointLog<ListMessagesEndpointBase>.ListMessagesFaulted(_logger)), HttpContext)).ConfigureAwait(false);
        }
    }
}
