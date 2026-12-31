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
/// Abstract base class for archiving a message (POST /messages/{Id}/archive).
/// </summary>
public abstract class ArchiveMessageEndpointBase : Endpoint<MessageIdRequest>
{
    private readonly IMessageService _messageService;
    private readonly ILogger<ArchiveMessageEndpointBase> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="ArchiveMessageEndpointBase"/> class.
    /// </summary>
    /// <param name="messageService">The message service.</param>
    /// <param name="logger">The logger.</param>
    protected ArchiveMessageEndpointBase(
        IMessageService messageService,
        ILogger<ArchiveMessageEndpointBase> logger)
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
        Post("/messages/{Id}/archive");
        Policies("messages:read");
        Summary(s => s.Summary = "Archive a message");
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
        MessagingEndpointLog<ArchiveMessageEndpointBase>.ArchivingMessage(_logger, req.Id.ToString());

        try
        {
            var result = await _messageService.Archive(req.Id, ct).ConfigureAwait(false);

            if (!result.IsSuccess)
            {
                MessagingEndpointLog<ArchiveMessageEndpointBase>.ArchiveFailed(_logger, req.Id.ToString(), result.CurrentMessage!);
                await Send.ResultAsync(MessagingFailures.Of(result, HttpContext)).ConfigureAwait(false);
                return;
            }

            MessagingEndpointLog<ArchiveMessageEndpointBase>.MessageArchived(_logger, req.Id.ToString());
            await Send.NoContentAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            MessagingEndpointLog<ArchiveMessageEndpointBase>.MessagingException(_logger, ex, "archive-message");
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(MessagingEndpointLog<ArchiveMessageEndpointBase>.ArchiveMessageFaulted(_logger)), HttpContext)).ConfigureAwait(false);
        }
    }
}
