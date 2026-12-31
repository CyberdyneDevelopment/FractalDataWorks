using System;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Services.Agents.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Claims.Abstractions;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Fdw.Results;

namespace Fdw.Operations.Endpoints.AgentActions;

/// <summary>
/// Abstract endpoint that denies a pending agent action.
/// </summary>
public abstract class DenyAgentActionEndpointBase : Endpoint<AgentActionIdRequest>
{
    private readonly IAgentActionService _agentActionService;
    private readonly ILogger<DenyAgentActionEndpointBase> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="DenyAgentActionEndpointBase"/> class.
    /// </summary>
    /// <param name="agentActionService">The agent action service.</param>
    /// <param name="logger">The logger instance.</param>
    protected DenyAgentActionEndpointBase(
        IAgentActionService agentActionService,
        ILogger<DenyAgentActionEndpointBase>? logger)
    {
        _agentActionService = agentActionService;
        _logger = logger ?? NullLogger<DenyAgentActionEndpointBase>.Instance;
    }

    /// <summary>Configures the endpoint route, policies, and OpenAPI metadata.</summary>
    public override void Configure()
    {
        Post("/agent-actions/{ActionId}/deny");
        Policies("agent-actions:manage");
        Summary(s => s.Summary = "Deny a pending agent action");
        ConfigureEndpoint();
    }

    /// <summary>Override to add tags or additional endpoint configuration.</summary>
    protected virtual void ConfigureEndpoint() { }

    /// <summary>Denies a pending agent action using the authenticated user's identity.</summary>
    public override async Task HandleAsync(AgentActionIdRequest req, CancellationToken ct)
    {
        var userIdClaim = CallerClaims.UserId(HttpContext.User);
        if (userIdClaim is null)
        {
            OperationsEndpointLog<DenyAgentActionEndpointBase>.AgentActionUserClaimNotFound(_logger);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(OperationsEndpointLog<DenyAgentActionEndpointBase>.DenyAgentActionNotSignedIn(_logger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        OperationsEndpointLog<DenyAgentActionEndpointBase>.ReviewingAgentAction(_logger, req.ActionId, "Denied");

        try
        {
            var result = await _agentActionService.Deny(req.ActionId, userIdClaim, ct).ConfigureAwait(false);

            if (result.IsCancelled)
            {
                await Send.ResultAsync(ResultHttpStatusMapper.Answer(result, HttpContext)).ConfigureAwait(false);
                return;
            }

            if (!result.IsSuccess)
            {
                OperationsEndpointLog<DenyAgentActionEndpointBase>.ReviewAgentActionFailed(_logger, req.ActionId, "Denied", result.CurrentMessage!);
                await Send.ResultAsync(ResultHttpStatusMapper.Answer(result, HttpContext)).ConfigureAwait(false);
                return;
            }

            OperationsEndpointLog<DenyAgentActionEndpointBase>.AgentActionReviewed(_logger, req.ActionId, "Denied", userIdClaim);
            await Send.NoContentAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            OperationsEndpointLog<DenyAgentActionEndpointBase>.ReviewAgentActionFailed(_logger, req.ActionId, "Denied", ex.Message);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(OperationsEndpointLog<DenyAgentActionEndpointBase>.DenyAgentActionFaulted(_logger)), HttpContext)).ConfigureAwait(false);
        }
    }
}
