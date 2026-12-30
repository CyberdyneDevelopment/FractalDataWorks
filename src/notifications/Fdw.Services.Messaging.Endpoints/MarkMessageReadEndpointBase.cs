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
/// Abstract base class for marking a message as read (POST /messages/{Id}/read).
/// </summary>
public abstract class MarkMessageReadEndpointBase : Endpoint<MessageIdRequest>
{
    private readonly IMessageService _messageService;
    private readonly ILogger<MarkMessageReadEndpointBase> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="MarkMessageReadEndpointBase"/> class.
    /// </summary>
    /// <param name="messageService">The message service.</param>
    /// <param name="logger">The logger.</param>
    protected MarkMessageReadEndpointBase(
        IMessageService messageService,
        ILogger<MarkMessageReadEndpointBase> logger)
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
        Post("/messages/{Id}/read");
        Policies("messages:read");
        Summary(s => s.Summary = "Mark a message as read");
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
        MessagingEndpointLog<MarkMessageReadEndpointBase>.MarkingMessageRead(_logger, req.Id.ToString());

        try
        {
            var result = await _messageService.MarkRead(req.Id, ct).ConfigureAwait(false);

            if (!result.IsSuccess)
            {
                MessagingEndpointLog<MarkMessageReadEndpointBase>.MarkReadFailed(_logger, req.Id.ToString(), result.CurrentMessage!);
                await Send.ResultAsync(ResultHttpStatusMapper.Answer(result, HttpContext)).ConfigureAwait(false);
                return;
            }

            MessagingEndpointLog<MarkMessageReadEndpointBase>.MessageMarkedRead(_logger, req.Id.ToString());
            await Send.NoContentAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            MessagingEndpointLog<MarkMessageReadEndpointBase>.MessagingException(_logger, ex, "mark-message-read");
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(MessagingEndpointLog<MarkMessageReadEndpointBase>.MarkMessageReadFaulted(_logger)), HttpContext)).ConfigureAwait(false);
        }
    }
}
