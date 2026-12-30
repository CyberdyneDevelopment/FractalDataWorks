using System;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Operations.Abstractions.Audit;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Multitenancy.Clients.Models;
using Fdw.Services.Multitenancy.Endpoints.Logging;
using Fdw.Services.Users;
using Fdw.Services.Users.Services;
using Microsoft.Extensions.Logging;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Fdw.Results;

namespace Fdw.Services.Multitenancy.Endpoints;

/// <summary>
/// Generic base endpoint for making a tenant together with its first administrator (FDW-1578).
/// </summary>
/// <remarks>
/// Only a platform administrator makes a tenant. The permission policy on the host's endpoint says who may call at all; the platform
/// administrator check here is the second half, because the policy is held by roles below the platform too. The endpoint resolves the
/// person, hands the work to <see cref="ITenantWriter"/>, records the change in the audit and answers with the tenant as it now is.
/// </remarks>
public abstract class CreateTenantEndpointBase : Endpoint<CreateTenantRequest, TenantDetailPayload>
{
    private readonly ITenantWriter _writer;
    private readonly ITenantProvider _tenants;
    private readonly IUserConfigurationProvider _users;
    private readonly IAdministrativeAudit _audit;
    private readonly ISystemRoleConfiguration _systemRoles;

    /// <summary>Gets the logger instance.</summary>
    protected ILogger<CreateTenantEndpointBase> EndpointLogger { get; }

    /// <summary>Initializes a new instance of the <see cref="CreateTenantEndpointBase"/> class.</summary>
    protected CreateTenantEndpointBase(
        ILogger<CreateTenantEndpointBase> logger,
        ITenantWriter writer,
        ITenantProvider tenants,
        IUserConfigurationProvider users,
        IAdministrativeAudit audit,
        ISystemRoleConfiguration systemRoles)
    {
        EndpointLogger = logger;
        _writer = writer;
        _tenants = tenants;
        _users = users;
        _audit = audit;
        _systemRoles = systemRoles;
    }

    /// <inheritdoc />
    public override void Configure()
    {
        Post("/tenants");
        ConfigureEndpoint();
    }

    /// <summary>Override to configure endpoint-specific settings (policy, summary, tags).</summary>
    protected abstract void ConfigureEndpoint();

    /// <inheritdoc />
    public override async Task HandleAsync(CreateTenantRequest req, CancellationToken ct)
    {
        if (!_systemRoles.IsPlatformAdmin(User))
        {
            TenantEndpointLog<CreateTenantEndpointBase>.PlatformAdministratorRequired(EndpointLogger);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(TenantEndpointLog<CreateTenantEndpointBase>.CreateTenantForbidden(EndpointLogger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var administrator = await FindAdministrator(req.FirstAdministrator, ct).ConfigureAwait(false);
        if (!administrator.HasSucceeded(out var administratorId))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(administrator, HttpContext)).ConfigureAwait(false);
            return;
        }

        // What the tenant is, is the caller's choice; there is no default (FDW-3823, FDW-9987).
        if (string.IsNullOrWhiteSpace(req.Implementation))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(TenantEndpointLog<CreateTenantEndpointBase>.CreateTenantImplementationIsRequired(EndpointLogger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var request = new NewTenant(
            req.Name, req.Slug, req.OrgPrefix, req.ConnectionName, req.Implementation, req.OrganizationSlug, new NewOrganizationWorkspace(administratorId, req.DefaultWorkspaceTemplate))
        {
            Administrator = new NewTenantAdministrator(administratorId, req.AdministratorRole),
        };
        var created = await _writer.Create(request, ct).ConfigureAwait(false);
        if (!created.HasSucceeded(out var createdValue))
        {
            await Send.ResultAsync(TenantProblem.Of(created.PassUp(), HttpContext)).ConfigureAwait(false);
            return;
        }

        TenantEndpointLog<CreateTenantEndpointBase>.TenantMade(EndpointLogger, createdValue, req.Slug, administratorId);
        await Answer(createdValue, req, administratorId, ct).ConfigureAwait(false);
    }

    // The route and the body name the person by id or by user name; either way they must already have an account.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<Guid>> FindAdministrator(string idOrName, CancellationToken ct)
    {
        var found = (Guid.TryParse(idOrName, out var id)
            ? await _users.Get(id, ct).ConfigureAwait(false)
            : await _users.Get(idOrName, ct).ConfigureAwait(false)).NoValueWhenMissing().WhenAbsent(
                () => Failure.From(TenantEndpointLog<CreateTenantEndpointBase>.CreateTenantFirstAdministratorNotFound(EndpointLogger, idOrName)));
        return found.HasSucceeded(out var user) ? Result<Guid>.Succeeded(user!.Id) : found.PassUp<Guid>();
    }

    // Records the change, then answers with the tenant as the rest of the system reads it.
    private async Task Answer(Guid tenantId, CreateTenantRequest req, Guid administratorId, CancellationToken ct)
    {
        // A tenant that was made is recorded whatever the caller does; a dropped request must not leave a made tenant unaudited (FDW-5271).
        var audited = await TenantChangeAudit.Record(_audit, "TenantMade", tenantId, null,
            $"Slug='{req.Slug}'; Name='{req.Name}'; Implementation='{req.Implementation}'; FirstAdministrator='{administratorId}'; Role='{req.AdministratorRole}'; DefaultWorkspace='{req.DefaultWorkspaceTemplate}'").ConfigureAwait(false);
        if (!audited.IsSuccess)
        {
            TenantEndpointLog<CreateTenantEndpointBase>.ChangeNotAudited(EndpointLogger, tenantId, audited.CurrentMessage);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(audited, HttpContext)).ConfigureAwait(false);
            return;
        }

        var tenant = await _tenants.Get(tenantId, ct).ConfigureAwait(false);
        if (!tenant.HasSucceeded(out var tenantValue) || tenantValue is null)
        {
            await Send.ResultAsync(TenantProblem.Of(tenant.PassUp(), HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.ResponseAsync(new TenantDetailPayload
        {
            Id = tenantValue.Id,
            Name = tenantValue.DisplayName,
            Slug = tenantValue.Slug,
            IsActive = tenantValue.IsActive,
            ConnectionName = tenantValue.ConnectionName,
            AvailableRoles = [.. tenantValue.AvailableRoles],
        }, 201, ct).ConfigureAwait(false);
    }
}
