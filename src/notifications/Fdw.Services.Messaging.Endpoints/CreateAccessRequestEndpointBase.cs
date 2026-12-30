using System;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Claims.Abstractions;
using Fdw.Services.Authentication.Abstractions;
using Fdw.Services.Messaging.Endpoints.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Fdw.Results;

namespace Fdw.Services.Messaging.Endpoints;

/// <summary>
/// Abstract base class for creating an access request (POST /access-requests).
/// </summary>
public abstract class CreateAccessRequestEndpointBase : Endpoint<CreateAccessRequestEndpointRequest, AccessRequestPayload>
{
    private readonly IAccessRequestService _accessRequestService;
    private readonly ILogger<CreateAccessRequestEndpointBase> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="CreateAccessRequestEndpointBase"/> class.
    /// </summary>
    /// <param name="accessRequestService">The access request service.</param>
    /// <param name="logger">The logger.</param>
    protected CreateAccessRequestEndpointBase(
        IAccessRequestService accessRequestService,
        ILogger<CreateAccessRequestEndpointBase> logger)
    {
        _accessRequestService = accessRequestService;
        _logger = logger;
    }

    /// <summary>
    /// Gets the access request service.
    /// </summary>
    protected IAccessRequestService AccessRequestService => _accessRequestService;

    /// <summary>
    /// Gets the logger.
    /// </summary>
    protected ILogger EndpointLogger => _logger;

    /// <inheritdoc/>
    public override void Configure()
    {
        Post("/access-requests");
        Policies("access-requests:read");
        Summary(s => s.Summary = "Create an access request");
        ConfigureEndpoint();
    }

    /// <summary>
    /// Additional endpoint-specific configuration. Override for custom setup.
    /// </summary>
    protected virtual void ConfigureEndpoint()
    {
    }

    /// <summary>
    /// Gets the endpoint type to use for CreatedAt responses.
    /// Override to specify the list endpoint type for your application.
    /// </summary>
    /// <returns>The type of the list endpoint, or null to use a 201 status without location header.</returns>
    protected virtual Type? GetListEndpointType() => null;

    /// <inheritdoc/>
    public override async Task HandleAsync(CreateAccessRequestEndpointRequest req, CancellationToken ct)
    {
                if (!CallerClaims.TryGetUserId(HttpContext.User, out var userId))
        {
            MessagingEndpointLog<CreateAccessRequestEndpointBase>.UserClaimNotFound(_logger);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(MessagingEndpointLog<CreateAccessRequestEndpointBase>.CreateAccessRequestNotSignedIn(_logger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var tenantIdClaim = HttpContext.User.FindFirst(ClaimDefinitions.tenantId.Name)?.Value;
        if (string.IsNullOrEmpty(tenantIdClaim) || !Guid.TryParse(tenantIdClaim, out var tenantId))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(MessagingEndpointLog<CreateAccessRequestEndpointBase>.CreateAccessRequestTenantContextRequired(_logger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        MessagingEndpointLog<CreateAccessRequestEndpointBase>.CreatingAccessRequest(_logger, req.RequestedResource, req.RequestedPermission);

        try
        {
            var request = new CreateAccessRequest
            {
                TenantId = tenantId,
                RequestingUserId = userId,
                RequestedResource = req.RequestedResource,
                RequestedPermission = req.RequestedPermission,
                Justification = req.Justification,
                ReferenceId = req.ReferenceId
            };

            var result = await _accessRequestService.RequestAccess(request, ct).ConfigureAwait(false);

            if (!result.HasSucceeded(out var resultValue))
            {
                MessagingEndpointLog<CreateAccessRequestEndpointBase>.AccessRequestCreateFailed(_logger, result.CurrentMessage!);
                await Send.ResultAsync(ResultHttpStatusMapper.Answer(result, HttpContext)).ConfigureAwait(false);
                return;
            }

            MessagingEndpointLog<CreateAccessRequestEndpointBase>.AccessRequestCreated(_logger, resultValue!.Id.ToString());
            await OnAccessRequestCreated(resultValue!, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            MessagingEndpointLog<CreateAccessRequestEndpointBase>.MessagingException(_logger, ex, "create-access-request");
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(MessagingEndpointLog<CreateAccessRequestEndpointBase>.CreateAccessRequestFaulted(_logger)), HttpContext)).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Called when an access request is created successfully. Override to customize the response.
    /// The default sends a 201 Created response.
    /// </summary>
    /// <param name="dto">The created access request.</param>
    /// <param name="ct">Cancellation token.</param>
    protected virtual Task OnAccessRequestCreated(AccessRequestPayload dto, CancellationToken ct)
    {
        return Send.ResponseAsync(dto, 201, ct);
    }
}
