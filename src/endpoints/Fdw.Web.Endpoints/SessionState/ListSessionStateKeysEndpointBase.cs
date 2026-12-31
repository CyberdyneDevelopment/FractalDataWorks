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
/// Base endpoint for listing all session state keys for the authenticated user.
/// Route: GET /session-state
/// </summary>
public abstract class ListSessionStateKeysEndpointBase : EndpointWithoutRequest<SessionStateKeysResponse>
{
    private readonly ISessionStateService _sessionState;
    private readonly ILogger<ListSessionStateKeysEndpointBase> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="ListSessionStateKeysEndpointBase"/> class.
    /// </summary>
    protected ListSessionStateKeysEndpointBase(ISessionStateService sessionState, ILogger<ListSessionStateKeysEndpointBase> logger)
    {
        _sessionState = sessionState;
        _logger = logger ?? NullLogger<ListSessionStateKeysEndpointBase>.Instance;
    }

    /// <inheritdoc/>
    public override void Configure()
    {
        Get("/session-state");
        Policies("authenticated");
        Summary(s => s.Summary = "List all session state keys");
        ConfigureEndpoint();
    }

    /// <summary>Override to add Tags or other endpoint configuration.</summary>
    protected virtual void ConfigureEndpoint() { }

    /// <inheritdoc/>
    public override async Task HandleAsync(CancellationToken ct)
    {
        if (CallerClaims.UserId(User) is not { } userId)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(SessionStateEndpointLog<ListSessionStateKeysEndpointBase>.ListSessionStateKeysNotSignedIn(_logger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        SessionStateEndpointLog<ListSessionStateKeysEndpointBase>.ListingKeys(_logger, userId);

        var result = await _sessionState.GetAllKeys(userId, ct).ConfigureAwait(false);

        if (!result.HasSucceeded(out var resultValue))
        {
            SessionStateEndpointLog<ListSessionStateKeysEndpointBase>.OperationFailed(_logger, "ListKeys");
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(result, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync(new SessionStateKeysResponse { Keys = resultValue! }, ct).ConfigureAwait(false);
    }
}
