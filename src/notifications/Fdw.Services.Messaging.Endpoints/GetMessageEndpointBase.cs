using System;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Services.Messaging.Endpoints.Models;
using Microsoft.Extensions.Logging;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Fdw.Results;

namespace Fdw.Services.Messaging.Endpoints;

/// <summary>
/// Abstract base class for getting a single message by ID (GET /messages/{Id}).
/// </summary>
public abstract class GetMessageEndpointBase : Endpoint<MessageIdRequest, MessagePayload>
{
    private readonly IMessageService _messageService;
    private readonly ILogger<GetMessageEndpointBase> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="GetMessageEndpointBase"/> class.
    /// </summary>
    /// <param name="messageService">The message service.</param>
    /// <param name="logger">The logger.</param>
    protected GetMessageEndpointBase(
        IMessageService messageService,
        ILogger<GetMessageEndpointBase> logger)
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
        Get("/messages/{Id}");
        Policies("messages:read");
        Summary(s => s.Summary = "Get a message by ID");
        ConfigureEndpoint();
    }

    /// <summary>
    /// Additional endpoint-specific configuration. Override for custom setup.
    /// </summary>
    protected virtual void ConfigureEndpoint()
    {
    }

    /// <inheritdoc/>
    public override async Task HandleAsync(MessageIdRequest req, CancellationToken ct)
    {
        MessagingEndpointLog<GetMessageEndpointBase>.FetchingMessage(_logger, req.Id.ToString());

        try
        {
            var result = await _messageService.GetMessage(req.Id, ct).ConfigureAwait(false);

            // A read that neither succeeded nor failed (a cancel) answers as itself, 499, never as the not-found below (FDW-6830).
            if (result.IsCancelled)
            {
                await Send.ResultAsync(ResultHttpStatusMapper.Answer(result, HttpContext)).ConfigureAwait(false);
                return;
            }

            if (!result.HasSucceeded(out var resultValue))
            {
                MessagingEndpointLog<GetMessageEndpointBase>.MessageFetchFailed(_logger, req.Id.ToString(), result.CurrentMessage!);
                await Send.ResultAsync(ResultHttpStatusMapper.Answer(result, HttpContext)).ConfigureAwait(false);
                return;
            }

            if (resultValue is null)
            {
                await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(MessagingEndpointLog<GetMessageEndpointBase>.GetMessageNotFound(_logger)), HttpContext)).ConfigureAwait(false);
                return;
            }

            MessagingEndpointLog<GetMessageEndpointBase>.MessageRetrieved(_logger, req.Id.ToString());
            await Send.OkAsync(resultValue, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            MessagingEndpointLog<GetMessageEndpointBase>.MessagingException(_logger, ex, "get-message");
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(MessagingEndpointLog<GetMessageEndpointBase>.GetMessageFaulted(_logger)), HttpContext)).ConfigureAwait(false);
        }
    }
}
