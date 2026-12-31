using System;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Claims.Abstractions;
using Fdw.Services.Authentication.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Multitenancy.Abstractions;
using Microsoft.Extensions.Logging;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Fdw.Results;
using Fdw.Services.Multitenancy.Endpoints.Logging;
using Fdw.Services.Tenants;

namespace Fdw.Services.Multitenancy.Endpoints;

/// <summary>
/// Generic base endpoint for getting the current authenticated user's tenant.
/// </summary>
public abstract class GetCurrentTenantEndpointBase : EndpointWithoutRequest<TenantDto>
{
    /// <summary>Initializes a new instance of the <see cref="GetCurrentTenantEndpointBase"/> class.</summary>
        private readonly ITenantProvider _tenantProvider;
    private readonly ISystemRoleConfiguration _systemRoleConfiguration;

    /// <summary>
    /// Gets the logger instance.
    /// </summary>
    protected ILogger<GetCurrentTenantEndpointBase> EndpointLogger { get; }

    /// <summary>Initializes a new instance of the <see cref="GetCurrentTenantEndpointBase"/> class.</summary>
    protected GetCurrentTenantEndpointBase(ILogger<GetCurrentTenantEndpointBase> logger, ITenantProvider tenantProvider, ISystemRoleConfiguration systemRoleConfiguration)
    {
        EndpointLogger = logger;
        _tenantProvider = tenantProvider;
        _systemRoleConfiguration = systemRoleConfiguration;
    }


    /// <summary>
    /// Gets the tenant provider.
    /// </summary>
    protected ITenantProvider TenantProvider => _tenantProvider;

    /// <inheritdoc />
    public override void Configure()
    {
        Get("/tenants/current");
        ConfigureEndpoint();
    }

    /// <summary>
    /// Override to configure endpoint-specific settings (auth, summary, etc.).
    /// </summary>
    protected abstract void ConfigureEndpoint();

    /// <inheritdoc />
    public override async Task HandleAsync(CancellationToken ct)
    {
        
        var tenantIdClaim = User.FindFirst(ClaimDefinitions.tenantId.Name)?.Value;
        if (string.IsNullOrEmpty(tenantIdClaim) || !Guid.TryParse(tenantIdClaim, out var tenantId))
        {
            OnNoTenantClaim();
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(TenantEndpointLog<GetCurrentTenantEndpointBase>.GetCurrentTenantNoTenantClaim(EndpointLogger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var tenantResult = await _tenantProvider.Get(tenantId, ct).ConfigureAwait(false);

        if (!tenantResult.HasSucceeded(out var tenantResultValue))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(tenantResult, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (tenantResultValue is null)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(TenantEndpointLog<GetCurrentTenantEndpointBase>.GetCurrentTenantTenantNotFound(EndpointLogger, tenantId)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var isAdmin = _systemRoleConfiguration.IsPlatformAdmin(User);
        var tenant = tenantResultValue;
        var dto = MapTenant(tenant, isAdmin);

        await Send.OkAsync(dto, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Maps a tenant entity to a DTO. Override to customize mapping.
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
    /// Called when the user has no tenant claim. Override for custom logging.
    /// </summary>
    protected virtual void OnNoTenantClaim()
    {
    }
}
