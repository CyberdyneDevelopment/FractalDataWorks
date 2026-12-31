using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Multitenancy.Abstractions;
using Microsoft.Extensions.Logging;
using Fdw.Claims.Abstractions;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Fdw.Services.Multitenancy.Endpoints.Logging;
using Fdw.Services.Tenants;

namespace Fdw.Services.Multitenancy.Endpoints;

/// <summary>
/// Generic base endpoint for getting a tenant by ID.
/// </summary>
public abstract class GetTenantEndpointBase : Endpoint<GetTenantRequest, TenantDto>
{
    /// <summary>Initializes a new instance of the <see cref="GetTenantEndpointBase"/> class.</summary>
        private readonly ITenantProvider _tenantProvider;
    private readonly ITenantAccess _access;
    private readonly ISystemRoleConfiguration _systemRoleConfiguration;

    /// <summary>
    /// Gets the logger instance.
    /// </summary>
    protected ILogger<GetTenantEndpointBase> EndpointLogger { get; }

    /// <summary>Initializes a new instance of the <see cref="GetTenantEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="tenantProvider">Reads the tenant asked for.</param>
    /// <param name="access">Answers whether the caller may act in it.</param>
    /// <param name="systemRoleConfiguration">Says which roles see every tenant.</param>
    protected GetTenantEndpointBase(ILogger<GetTenantEndpointBase> logger, ITenantProvider tenantProvider, ITenantAccess access, ISystemRoleConfiguration systemRoleConfiguration)
    {
        EndpointLogger = logger;
        _tenantProvider = tenantProvider;
        _access = access;
        _systemRoleConfiguration = systemRoleConfiguration;
    }


    /// <summary>
    /// Gets the tenant provider.
    /// </summary>
    protected ITenantProvider TenantProvider => _tenantProvider;

    /// <inheritdoc />
    public override void Configure()
    {
        Get("/tenants/{Id}");
        ConfigureEndpoint();
    }

    /// <summary>
    /// Override to configure endpoint-specific settings (auth, summary, etc.).
    /// </summary>
    protected abstract void ConfigureEndpoint();

    /// <inheritdoc />
    public override async Task HandleAsync(GetTenantRequest req, CancellationToken ct)
    {
        
        Result<ITenant> tenantResult;
        if (Guid.TryParse(req.Id, out var parsedId))
        {
            tenantResult = await _tenantProvider.Get(parsedId, ct).ConfigureAwait(false);
        }
        else
        {
            tenantResult = await _tenantProvider.Get(req.Id, ct).ConfigureAwait(false);
            if (!tenantResult.HasSucceeded(out var bySlug) || bySlug is null)
            {
                var lower = req.Id.ToLowerInvariant();
                if (!string.Equals(lower, req.Id, StringComparison.Ordinal))
                {
                    tenantResult = await _tenantProvider.Get(lower, ct).ConfigureAwait(false);
                }
            }
        }

        if (!tenantResult.HasSucceeded(out var tenant))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(tenantResult, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (tenant is null)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(TenantEndpointLog<GetTenantEndpointBase>.GetTenantTenantNotFound(EndpointLogger, req.Id)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var isAdmin = _systemRoleConfiguration.IsPlatformAdmin(User);
        var userId = CallerClaims.UserId(User);

        if (!isAdmin && !string.IsNullOrEmpty(userId))
        {
            var access = await ValidateTenantAccess(tenant.Id, userId, ct).ConfigureAwait(false);
            if (!access.HasSucceeded(out var hasAccess))
            {
                await Send.ResultAsync(ResultHttpStatusMapper.Answer(access, HttpContext)).ConfigureAwait(false);
                return;
            }

            if (!hasAccess)
            {
                OnAccessDenied(userId, tenant.Id);
                await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(TenantEndpointLog<GetTenantEndpointBase>.GetTenantForbidden(EndpointLogger)), HttpContext)).ConfigureAwait(false);
                return;
            }
        }

        var dto = MapTenant(tenant, isAdmin);
        await Send.OkAsync(dto, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Validates whether the user has access to the tenant.
    /// Override to customize access validation logic.
    /// </summary>
    /// <param name="tenantId">The tenant.</param>
    /// <param name="userId">The user.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>Whether the user has access, or the failure of the check.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected virtual Task<Result<bool>> ValidateTenantAccess(Guid tenantId, string userId, CancellationToken ct)
        => _access.ValidateTenantAccess(tenantId, userId, ct);

    /// <summary>
    /// Maps a tenant entity to a DTO.
    /// Override to customize mapping.
    /// </summary>
    protected virtual TenantDto MapTenant(ITenant tenant, bool isAdmin)
    {
        return new TenantDto
        {
            Id = tenant.Id,
            Name = tenant.Name,
            Slug = tenant.Slug,
            IsActive = tenant.IsActive,
            Implementation = tenant.Implementation,
            IsSelectable = tenant.IsSelectable,
            IsPermanent = tenant.IsPermanent,
            ConnectionName = isAdmin ? tenant.ConnectionName : null,
            Theme = TenantThemeDto.FromTheme(tenant.Theme),
            AvailableRoles = tenant.AvailableRoles.ToList()
        };
    }

    /// <summary>
    /// Called when access is denied. Override for custom logging.
    /// </summary>
    protected virtual void OnAccessDenied(string userId, Guid tenantId)
    {
    }
}
