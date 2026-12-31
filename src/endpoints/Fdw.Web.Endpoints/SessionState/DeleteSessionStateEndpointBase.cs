using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Services.SessionState;
using Fdw.Web.Endpoints.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Claims.Abstractions;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Fdw.Results;

namespace Fdw.Web.Endpoints.SessionState;

/// <summary>
/// Base endpoint for deleting a single session state entry for the authenticated user.
/// Route: DELETE /session-state/{Key}
/// </summary>
public abstract class DeleteSessionStateEndpointBase : Endpoint<SessionStateKeyRequest>
{
    private readonly ISessionStateService _sessionState;
    private readonly ILogger<DeleteSessionStateEndpointBase> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="DeleteSessionStateEndpointBase"/> class.
    /// </summary>
    protected DeleteSessionStateEndpointBase(ISessionStateService sessionState, ILogger<DeleteSessionStateEndpointBase> logger)
    {
        _sessionState = sessionState;
        _logger = logger ?? NullLogger<DeleteSessionStateEndpointBase>.Instance;
    }

    /// <inheritdoc/>
    public override void Configure()
    {
        Delete("/session-state/{Key}");
        Policies("authenticated");
        Summary(s => s.Summary = "Delete a session state entry");
        ConfigureEndpoint();
    }

    /// <summary>Override to add Tags or other endpoint configuration.</summary>
    protected virtual void ConfigureEndpoint() { }

    /// <inheritdoc/>
    public override async Task HandleAsync(SessionStateKeyRequest req, CancellationToken ct)
    {
        if (CallerClaims.UserId(User) is not { } userId)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(SessionStateEndpointLog<DeleteSessionStateEndpointBase>.DeleteSessionStateNotSignedIn(_logger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        SessionStateEndpointLog<DeleteSessionStateEndpointBase>.DeletingState(_logger, userId, req.Key);

        var result = await _sessionState.DeleteState(userId, req.Key, ct).ConfigureAwait(false);

        if (!result.HasSucceeded(out _))
        {
            SessionStateEndpointLog<DeleteSessionStateEndpointBase>.OperationFailed(_logger, "Delete");
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(result, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.NoContentAsync(ct).ConfigureAwait(false);
    }
}
