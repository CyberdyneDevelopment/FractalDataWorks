using System.Text.Json;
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
/// Base endpoint for getting a session state value by key for the authenticated user.
/// Route: GET /session-state/{Key}
/// </summary>
public abstract class GetSessionStateEndpointBase : Endpoint<SessionStateKeyRequest, SessionStateEntryResponse>
{
    private readonly ISessionStateService _sessionState;
    private readonly ILogger<GetSessionStateEndpointBase> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="GetSessionStateEndpointBase"/> class.
    /// </summary>
    protected GetSessionStateEndpointBase(ISessionStateService sessionState, ILogger<GetSessionStateEndpointBase> logger)
    {
        _sessionState = sessionState;
        _logger = logger ?? NullLogger<GetSessionStateEndpointBase>.Instance;
    }

    /// <inheritdoc/>
    public override void Configure()
    {
        Get("/session-state/{Key}");
        Policies("authenticated");
        Summary(s => s.Summary = "Get session state value by key");
        ConfigureEndpoint();
    }

    /// <summary>Override to add Tags or other endpoint configuration.</summary>
    protected virtual void ConfigureEndpoint() { }

    /// <inheritdoc/>
    public override async Task HandleAsync(SessionStateKeyRequest req, CancellationToken ct)
    {
        if (CallerClaims.UserId(User) is not { } userId)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(SessionStateEndpointLog<GetSessionStateEndpointBase>.GetSessionStateNotSignedIn(_logger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        SessionStateEndpointLog<GetSessionStateEndpointBase>.GettingState(_logger, userId, req.Key);

        var result = await _sessionState.GetState<JsonElement>(userId, req.Key, ct).ConfigureAwait(false);

        if (result.IsFailure || result.IsCancelled)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(result, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (!result.HasSucceeded(out var resultValue) || resultValue.ValueKind == JsonValueKind.Undefined)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(SessionStateEndpointLog<GetSessionStateEndpointBase>.GetSessionStateNotFound(_logger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync(new SessionStateEntryResponse
        {
            Key = req.Key,
            Value = resultValue
        }, ct).ConfigureAwait(false);
    }
}
