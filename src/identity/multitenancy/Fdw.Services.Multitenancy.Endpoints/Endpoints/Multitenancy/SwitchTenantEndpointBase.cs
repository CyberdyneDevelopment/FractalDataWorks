using System;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Results;
using Fdw.Services.Multitenancy.Abstractions;
using Microsoft.Extensions.Logging;
using Fdw.Services.Multitenancy.Clients.Models;
using Fdw.Claims.Abstractions;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Fdw.Services.Multitenancy.Endpoints.Logging;
using Fdw.Services.Tenants;

namespace Fdw.Services.Multitenancy.Endpoints;

/// <summary>
/// Generic base endpoint for switching the current user's active tenant.
/// </summary>
public abstract class SwitchTenantEndpointBase : Endpoint<SwitchTenantRequest, SwitchTenantDto>
{
    /// <summary>Initializes a new instance of the <see cref="SwitchTenantEndpointBase"/> class.</summary>
        private readonly ITenantProvider _tenantProvider;
    private readonly ITenantAccess _access;

    /// <summary>
    /// Gets the logger instance.
    /// </summary>
    protected ILogger<SwitchTenantEndpointBase> EndpointLogger { get; }

    /// <summary>Initializes a new instance of the <see cref="SwitchTenantEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="tenantProvider">Reads the tenant switched into.</param>
    /// <param name="access">Answers whether the caller may act in it.</param>
    protected SwitchTenantEndpointBase(ILogger<SwitchTenantEndpointBase> logger, ITenantProvider tenantProvider, ITenantAccess access)
    {
        EndpointLogger = logger;
        _tenantProvider = tenantProvider;
        _access = access;
    }


    /// <summary>
    /// Gets the tenant provider.
    /// </summary>
    protected ITenantProvider TenantProvider => _tenantProvider;

    /// <inheritdoc />
    public override void Configure()
    {
        Post("/tenants/switch");
        ConfigureEndpoint();
    }

    /// <summary>
    /// Override to configure endpoint-specific settings (auth, summary, etc.).
    /// </summary>
    protected abstract void ConfigureEndpoint();

    /// <inheritdoc />
    public override async Task HandleAsync(SwitchTenantRequest req, CancellationToken ct)
    {
        
        var userId = CallerClaims.UserId(User);
        if (string.IsNullOrEmpty(userId))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(TenantEndpointLog<SwitchTenantEndpointBase>.SwitchTenantForbidden(EndpointLogger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var hasAccess = await _access.ValidateTenantAccess(req.TenantId, userId, ct).ConfigureAwait(false);
        if (!hasAccess.HasSucceeded(out var mayAct))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(hasAccess, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (!mayAct)
        {
            OnAccessDenied(userId, req.TenantId);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(TenantEndpointLog<SwitchTenantEndpointBase>.SwitchTenantForbidden2(EndpointLogger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var tenantResult = await _tenantProvider.Get(req.TenantId, ct).ConfigureAwait(false);
        if (!tenantResult.HasSucceeded(out var tenantResultValue))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(tenantResult, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (tenantResultValue is null)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(TenantEndpointLog<SwitchTenantEndpointBase>.SwitchTenantTenantNotFound(EndpointLogger, req.TenantId)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var tenant = tenantResultValue;
        if (!tenant.IsSelectable)
        {
            OnAccessDenied(userId, req.TenantId);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(TenantEndpointLog<SwitchTenantEndpointBase>.SwitchTenantNotSelectable(EndpointLogger, req.TenantId)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var tokenResult = await GenerateNewToken(userId, tenant, ct).ConfigureAwait(false);
        if (!tokenResult.HasSucceeded(out var token))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(tokenResult, HttpContext)).ConfigureAwait(false);
            return;
        }

        OnTenantSwitched(userId, req.TenantId);

        var response = new SwitchTenantDto
        {
            Success = true,
            AccessToken = token.AccessToken,
            ExpiresAt = token.ExpiresAt,
            Message = "Tenant switched successfully",
            Tenant = MapTenant(tenant)
        };

        await Send.OkAsync(response, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Issues the caller a new access token for <paramref name="tenant"/> — the tenant they will act
    /// in from now on. It carries that tenant and only the roles the caller holds in it.
    /// </summary>
    /// <remarks>
    /// Switching is re-issuing, never a header or a session flag: the tenant on the token is the ONE
    /// active tenant, which row-level security and every endpoint read (FDW-825).
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected abstract Task<Result<(string AccessToken, DateTimeOffset ExpiresAt)>> GenerateNewToken(
        string userId,
        ITenant tenant,
        CancellationToken ct);

    /// <summary>
    /// Maps a tenant entity to a DTO. Override to customize mapping.
    /// </summary>
    protected virtual TenantDto MapTenant(ITenant tenant)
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
            ConnectionName = null,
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

    /// <summary>
    /// Called when tenant switch succeeds. Override for custom logging.
    /// </summary>
    protected virtual void OnTenantSwitched(string userId, Guid tenantId)
    {
    }
}
