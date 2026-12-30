using System;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Claims.Abstractions;
using Fdw.Operations.Abstractions.Audit;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Multitenancy.Endpoints.Logging;
using Fdw.Services.Multitenancy.Logging;
using Microsoft.Extensions.Logging;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Fdw.Services.Organizations.Logging;

namespace Fdw.Services.Multitenancy.Endpoints;

/// <summary>
/// Generic base endpoint for acting in another department: <c>POST /organizations/switch</c> (FDW-1802). The caller keeps the company
/// they act in and asks for a new token that also carries the department. Whether they may act there is the issuance check every token
/// passes: the department is in their company, is active, and they hold access in it. Like the switch of company, a person who may not is
/// told so (403) before the flow runs. The switch is recorded in the administrative audit at the Organization level, naming the department.
/// </summary>
public abstract class SwitchOrganizationEndpointBase : Endpoint<SwitchOrganizationRequest, SwitchOrganizationDto>
{
    private readonly IOrganizationConfigurationProvider _organizations;
    private readonly ITenantAccess _access;
    private readonly IAdministrativeAudit _audit;

    /// <summary>Gets the logger instance.</summary>
    protected ILogger<SwitchOrganizationEndpointBase> EndpointLogger { get; }

    /// <summary>Initializes a new instance of the <see cref="SwitchOrganizationEndpointBase"/> class.</summary>
    protected SwitchOrganizationEndpointBase(ILogger<SwitchOrganizationEndpointBase> logger, IOrganizationConfigurationProvider organizations, ITenantAccess access, IAdministrativeAudit audit)
    {
        EndpointLogger = logger;
        _organizations = organizations;
        _access = access;
        _audit = audit;
    }

    /// <inheritdoc />
    public override void Configure()
    {
        Post("/organizations/switch");
        ConfigureEndpoint();
    }

    /// <summary>Override to configure endpoint-specific settings (policy, summary, tags).</summary>
    protected abstract void ConfigureEndpoint();

    /// <summary>
    /// Issues the caller a new access token for the company they act in and the department they asked for. Switching is re-issuing, never a header
    /// or a session flag: the department on the token is the one every endpoint reads.
    /// </summary>
    /// <param name="userId">The caller.</param>
    /// <param name="tenantId">The company the caller acts in.</param>
    /// <param name="organization">The department to act in.</param>
    /// <param name="cancellationToken">Cancels the issue.</param>
    /// <returns>The token and when it expires, or the reason the caller may not act in the department.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected abstract Task<Result<(string AccessToken, DateTimeOffset ExpiresAt)>> GenerateNewToken(
        Guid userId, Guid tenantId, IOrganizationImplementationConfiguration organization, CancellationToken cancellationToken);

    /// <inheritdoc />
    public override async Task HandleAsync(SwitchOrganizationRequest req, CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirst(ClaimDefinitions.sub.Name)?.Value, out var userId)
            || !Guid.TryParse(User.FindFirst(ClaimDefinitions.tenantId.Name)?.Value, out var tenantId))
        {
            OrganizationSwitchEndpointLog<SwitchOrganizationEndpointBase>.CallerNotIdentified(EndpointLogger);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(OrganizationSwitchEndpointLog<SwitchOrganizationEndpointBase>.SwitchOrganizationForbidden(EndpointLogger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var organization = (await _organizations.Get(req.OrganizationId, ct).ConfigureAwait(false)).WhenAbsent(
            () => Failure.From(OrganizationLookupLog<SwitchOrganizationEndpointBase>.OrganizationNotFound(EndpointLogger, req.OrganizationId)));
        if (!organization.HasSucceeded(out var organizationValue) || organizationValue is null)
        {
            await Send.ResultAsync(TenantProblem.Of(organization.PassUp(), HttpContext)).ConfigureAwait(false);
            return;
        }

        if (organizationValue.TenantId != tenantId)
        {
            OrganizationSwitchEndpointLog<SwitchOrganizationEndpointBase>.OtherTenant(EndpointLogger, userId, organizationValue.Id, tenantId);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(OrganizationSwitchEndpointLog<SwitchOrganizationEndpointBase>.SwitchOrganizationForbidden2(EndpointLogger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var access = await _access.ValidateOrganizationAccess(tenantId, organizationValue.Id, userId.ToString(), ct).ConfigureAwait(false);
        if (!access.HasSucceeded(out var accessValue))
        {
            await Send.ResultAsync(TenantProblem.Of(access.PassUp(), HttpContext)).ConfigureAwait(false);
            return;
        }

        if (!accessValue)
        {
            OrganizationSwitchEndpointLog<SwitchOrganizationEndpointBase>.AccessDenied(EndpointLogger, userId, organizationValue.Id);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(OrganizationSwitchEndpointLog<SwitchOrganizationEndpointBase>.SwitchOrganizationForbidden3(EndpointLogger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var token = await GenerateNewToken(userId, tenantId, organizationValue, ct).ConfigureAwait(false);
        if (!token.HasSucceeded(out var tokenValue))
        {
            await Send.ResultAsync(TenantProblem.Of(token.PassUp(), HttpContext)).ConfigureAwait(false);
            return;
        }

        var audited = await OrganizationChangeAudit.Record(_audit, "OrganizationSwitched", organizationValue.Id, null, null).ConfigureAwait(false);
        if (!audited.IsSuccess)
        {
            OrganizationSwitchEndpointLog<SwitchOrganizationEndpointBase>.SwitchNotAudited(EndpointLogger, userId, organizationValue.Id, audited.CurrentMessage);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(audited, HttpContext)).ConfigureAwait(false);
            return;
        }

        OrganizationSwitchEndpointLog<SwitchOrganizationEndpointBase>.Switched(EndpointLogger, userId, organizationValue.Id, tenantId);
        await Send.OkAsync(
            new SwitchOrganizationDto
            {
                Success = true,
                AccessToken = tokenValue.AccessToken,
                ExpiresAt = tokenValue.ExpiresAt,
                Organization = OrganizationMap.Of(organizationValue),
            },
            ct).ConfigureAwait(false);
    }
}
