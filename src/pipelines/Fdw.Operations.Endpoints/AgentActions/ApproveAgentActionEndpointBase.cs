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
/// Abstract endpoint that approves a pending agent action.
/// </summary>
public abstract class ApproveAgentActionEndpointBase : Endpoint<AgentActionIdRequest>
{
    private readonly IAgentActionService _agentActionService;
    private readonly ILogger<ApproveAgentActionEndpointBase> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="ApproveAgentActionEndpointBase"/> class.
    /// </summary>
    /// <param name="agentActionService">The agent action service.</param>
    /// <param name="logger">The logger instance.</param>
    protected ApproveAgentActionEndpointBase(
        IAgentActionService agentActionService,
        ILogger<ApproveAgentActionEndpointBase>? logger)
    {
        _agentActionService = agentActionService;
        _logger = logger ?? NullLogger<ApproveAgentActionEndpointBase>.Instance;
    }

    /// <summary>Configures the endpoint route, policies, and OpenAPI metadata.</summary>
    public override void Configure()
    {
        Post("/agent-actions/{ActionId}/approve");
        Policies("agent-actions:manage");
        Summary(s => s.Summary = "Approve a pending agent action");
        ConfigureEndpoint();
    }

    /// <summary>Override to add tags or additional endpoint configuration.</summary>
    protected virtual void ConfigureEndpoint() { }

    /// <summary>Approves a pending agent action using the authenticated user's identity.</summary>
    public override async Task HandleAsync(AgentActionIdRequest req, CancellationToken ct)
    {
        var userIdClaim = CallerClaims.UserId(HttpContext.User);
        if (userIdClaim is null)
        {
            OperationsEndpointLog<ApproveAgentActionEndpointBase>.AgentActionUserClaimNotFound(_logger);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(OperationsEndpointLog<ApproveAgentActionEndpointBase>.ApproveAgentActionNotSignedIn(_logger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        OperationsEndpointLog<ApproveAgentActionEndpointBase>.ReviewingAgentAction(_logger, req.ActionId, "Approved");

        try
        {
            var result = await _agentActionService.Approve(req.ActionId, userIdClaim, ct).ConfigureAwait(false);

            if (result.IsCancelled)
            {
                await Send.ResultAsync(ResultHttpStatusMapper.Answer(result, HttpContext)).ConfigureAwait(false);
                return;
            }

            if (!result.IsSuccess)
            {
                OperationsEndpointLog<ApproveAgentActionEndpointBase>.ReviewAgentActionFailed(_logger, req.ActionId, "Approved", result.CurrentMessage!);
                await Send.ResultAsync(ResultHttpStatusMapper.Answer(result, HttpContext)).ConfigureAwait(false);
                return;
            }

            OperationsEndpointLog<ApproveAgentActionEndpointBase>.AgentActionReviewed(_logger, req.ActionId, "Approved", userIdClaim);
            await Send.NoContentAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            OperationsEndpointLog<ApproveAgentActionEndpointBase>.ReviewAgentActionFailed(_logger, req.ActionId, "Approved", ex.Message);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(OperationsEndpointLog<ApproveAgentActionEndpointBase>.ApproveAgentActionFaulted(_logger)), HttpContext)).ConfigureAwait(false);
        }
    }
}
