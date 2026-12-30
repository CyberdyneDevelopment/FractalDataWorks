using System;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Claims.Abstractions;
using Fdw.Operations.Abstractions.Audit;
using Fdw.Services.Abstractions;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Multitenancy.Endpoints.Logging;
using Fdw.Services.Multitenancy.Logging;
using Fdw.Services.Users.Services;
using Microsoft.Extensions.Logging;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Fdw.Results;
using Fdw.Services.Organizations.Logging;

namespace Fdw.Services.Multitenancy.Endpoints;

/// <summary>
/// Generic base endpoint for making an organization with its starting roles and first administrator: <c>POST /organizations</c>
/// (FDW-1758). The organization is made in the tenant the caller acts in; a platform administrator makes one in another tenant by
/// switching to it first.
/// </summary>
public abstract class CreateOrganizationEndpointBase : Endpoint<CreateOrganizationRequest, OrganizationSummaryResponse>
{
    private readonly IOrganizationWriter _writer;
    private readonly IOrganizationConfigurationProvider _organizations;
    private readonly IAdministrativeAudit _audit;

    /// <summary>Gets the logger instance.</summary>
    protected ILogger<CreateOrganizationEndpointBase> EndpointLogger { get; }

    /// <summary>Initializes a new instance of the <see cref="CreateOrganizationEndpointBase"/> class.</summary>
    protected CreateOrganizationEndpointBase(ILogger<CreateOrganizationEndpointBase> logger, IOrganizationWriter writer, IOrganizationConfigurationProvider organizations, IAdministrativeAudit audit)
    {
        EndpointLogger = logger;
        _writer = writer;
        _organizations = organizations;
        _audit = audit;
    }

    /// <inheritdoc />
    public override void Configure()
    {
        Post("/organizations");
        ConfigureEndpoint();
    }

    /// <summary>Override to configure endpoint-specific settings (policy, summary, tags).</summary>
    protected abstract void ConfigureEndpoint();

    /// <inheritdoc />
    public override async Task HandleAsync(CreateOrganizationRequest req, CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirst(ClaimDefinitions.tenantId.Name)?.Value, out var tenantId))
        {
            OrganizationAdminEndpointLog<CreateOrganizationEndpointBase>.CallerActsInNoTenant(EndpointLogger);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(OrganizationAdminEndpointLog<CreateOrganizationEndpointBase>.CreateOrganizationForbidden(EndpointLogger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var request = new NewOrganization(tenantId, req.Name, req.Slug, new NewOrganizationWorkspace(req.FirstAdministrator, req.DefaultWorkspaceTemplate))
        {
            Administrator = new NewOrganizationAdministrator(req.FirstAdministrator, req.AdministratorRole, req.CopyRolesFrom),
        };
        if (!string.IsNullOrWhiteSpace(req.Implementation))
            request = request with { Type = req.Implementation };
        var created = await _writer.Create(request, ct).ConfigureAwait(false);
        if (!created.HasSucceeded(out var createdValue))
        {
            await Send.ResultAsync(TenantProblem.Of(created.PassUp(), HttpContext)).ConfigureAwait(false);
            return;
        }

        var organizationId = createdValue;
        var audited = await OrganizationChangeAudit.Record(_audit, "OrganizationMade", organizationId, null,
            $"Slug='{req.Slug}'; Name='{req.Name}'; FirstAdministrator='{req.FirstAdministrator}'; Role='{req.AdministratorRole}'; RolesFrom='{req.CopyRolesFrom}'; DefaultWorkspace='{req.DefaultWorkspaceTemplate}'")
            .ConfigureAwait(false);
        if (!audited.IsSuccess)
        {
            OrganizationAdminEndpointLog<CreateOrganizationEndpointBase>.ChangeNotAudited(EndpointLogger, organizationId, audited.CurrentMessage);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(audited, HttpContext)).ConfigureAwait(false);
            return;
        }

        OrganizationAdminEndpointLog<CreateOrganizationEndpointBase>.OrganizationMade(EndpointLogger, organizationId, tenantId);
        var made = (await _organizations.Get(organizationId, ct).ConfigureAwait(false)).WhenAbsent(
            () => Failure.From(OrganizationLookupLog<CreateOrganizationEndpointBase>.OrganizationNotFound(EndpointLogger, organizationId)));
        if (!made.HasSucceeded(out var madeValue) || madeValue is null)
        {
            await Send.ResultAsync(TenantProblem.Of(made.PassUp(), HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.ResponseAsync(OrganizationMap.Of(madeValue), 201, ct).ConfigureAwait(false);
    }
}
