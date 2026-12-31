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
/// Base endpoint for upserting a session state value for the authenticated user.
/// Route: PATCH /session-state/{Key}
/// </summary>
public abstract class UpsertSessionStateEndpointBase : Endpoint<UpsertSessionStateRequest>
{
    private readonly ISessionStateService _sessionState;
    private readonly ILogger<UpsertSessionStateEndpointBase> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="UpsertSessionStateEndpointBase"/> class.
    /// </summary>
    protected UpsertSessionStateEndpointBase(ISessionStateService sessionState, ILogger<UpsertSessionStateEndpointBase> logger)
    {
        _sessionState = sessionState;
        _logger = logger ?? NullLogger<UpsertSessionStateEndpointBase>.Instance;
    }

    /// <inheritdoc/>
    public override void Configure()
    {
        Patch("/session-state/{Key}");
        Policies("authenticated");
        Summary(s => s.Summary = "Upsert session state value");
        ConfigureEndpoint();
    }

    /// <summary>Override to add Tags or other endpoint configuration.</summary>
    protected virtual void ConfigureEndpoint() { }

    /// <inheritdoc/>
    public override async Task HandleAsync(UpsertSessionStateRequest req, CancellationToken ct)
    {
        if (CallerClaims.UserId(User) is not { } userId)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(SessionStateEndpointLog<UpsertSessionStateEndpointBase>.UpsertSessionStateNotSignedIn(_logger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        SessionStateEndpointLog<UpsertSessionStateEndpointBase>.UpsertingState(_logger, userId, req.Key);

        var result = await _sessionState.SaveState(userId, req.Key, req.Value, ct).ConfigureAwait(false);

        if (!result.HasSucceeded(out _))
        {
            SessionStateEndpointLog<UpsertSessionStateEndpointBase>.OperationFailed(_logger, "Upsert");
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(result, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.NoContentAsync(ct).ConfigureAwait(false);
    }
}
