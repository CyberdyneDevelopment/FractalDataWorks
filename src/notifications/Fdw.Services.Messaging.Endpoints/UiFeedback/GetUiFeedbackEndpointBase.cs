using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Services.Messaging.Endpoints.Models;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Messaging.Endpoints;

/// <summary>
/// Reads one UI comment (GET /ui-feedback/{Id}).
/// </summary>
public abstract class GetUiFeedbackEndpointBase : Endpoint<UiFeedbackIdRequest, UiFeedbackResponse>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="GetUiFeedbackEndpointBase"/> class.
    /// </summary>
    /// <param name="feedback">The UI comment service.</param>
    /// <param name="logger">The logger of the concrete endpoint.</param>
    protected GetUiFeedbackEndpointBase(IUiFeedbackService feedback, ILogger<GetUiFeedbackEndpointBase> logger)
    {
        Feedback = feedback;
        EndpointLogger = logger;
    }

    /// <summary>Gets the UI comment service.</summary>
    protected IUiFeedbackService Feedback { get; }

    /// <summary>Gets the logger of the concrete endpoint.</summary>
    protected ILogger<GetUiFeedbackEndpointBase> EndpointLogger { get; }

    /// <inheritdoc/>
    public override void Configure()
    {
        Get("/ui-feedback/{Id}");
        Policies("authenticated");
        Summary(s => s.Summary = "Read a UI comment");
        ConfigureEndpoint();
    }

    /// <summary>
    /// Additional endpoint-specific configuration. Override for custom setup, such as tags.
    /// </summary>
    protected virtual void ConfigureEndpoint()
    {
    }

    /// <inheritdoc/>
    public override async Task HandleAsync(UiFeedbackIdRequest req, CancellationToken ct)
    {
        MessagingEndpointLog<GetUiFeedbackEndpointBase>.TraceUiFeedbackEndpoint(EndpointLogger, "get");

        var read = await Feedback.Get(req.Id, ct).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is not { } comment)
        {
            await Send.ResultAsync(MessagingFailures.Of(read.PassUp(), HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync(UiFeedbackResponse.Of(comment), ct).ConfigureAwait(false);
    }
}
