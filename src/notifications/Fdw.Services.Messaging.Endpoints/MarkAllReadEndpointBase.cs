using System;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Fdw.Claims.Abstractions;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Fdw.Results;

namespace Fdw.Services.Messaging.Endpoints;

/// <summary>
/// Abstract base class for marking all messages as read (POST /messages/mark-all-read).
/// </summary>
public abstract class MarkAllReadEndpointBase : EndpointWithoutRequest
{
    private readonly IMessageService _messageService;
    private readonly ILogger<MarkAllReadEndpointBase> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="MarkAllReadEndpointBase"/> class.
    /// </summary>
    /// <param name="messageService">The message service.</param>
    /// <param name="logger">The logger.</param>
    protected MarkAllReadEndpointBase(
        IMessageService messageService,
        ILogger<MarkAllReadEndpointBase> logger)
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
        Post("/messages/mark-all-read");
        Policies("messages:read");
        Summary(s => s.Summary = "Mark all messages as read");
        ConfigureEndpoint();
    }

    /// <summary>
    /// Additional endpoint-specific configuration. Override for custom setup.
    /// </summary>
    protected virtual void ConfigureEndpoint()
    {
    }

    /// <inheritdoc/>
    public override async Task HandleAsync(CancellationToken ct)
    {
                if (!CallerClaims.TryGetUserId(HttpContext.User, out var userId))
        {
            MessagingEndpointLog<MarkAllReadEndpointBase>.UserClaimNotFound(_logger);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(MessagingEndpointLog<MarkAllReadEndpointBase>.MarkAllReadNotSignedIn(_logger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        MessagingEndpointLog<MarkAllReadEndpointBase>.MarkingAllRead(_logger, userId.ToString());

        try
        {
            var result = await _messageService.MarkAllRead(userId, ct).ConfigureAwait(false);

            if (!result.IsSuccess)
            {
                MessagingEndpointLog<MarkAllReadEndpointBase>.MarkAllReadFailed(_logger, userId.ToString(), result.CurrentMessage!);
                await Send.ResultAsync(ResultHttpStatusMapper.Answer(result, HttpContext)).ConfigureAwait(false);
                return;
            }

            MessagingEndpointLog<MarkAllReadEndpointBase>.AllMessagesMarkedRead(_logger, userId.ToString());
            await Send.NoContentAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            MessagingEndpointLog<MarkAllReadEndpointBase>.MessagingException(_logger, ex, "mark-all-read");
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(MessagingEndpointLog<MarkAllReadEndpointBase>.MarkAllReadFaulted(_logger)), HttpContext)).ConfigureAwait(false);
        }
    }
}
