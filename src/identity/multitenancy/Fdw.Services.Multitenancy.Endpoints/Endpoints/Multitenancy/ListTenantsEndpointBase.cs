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
using Fdw.Services.Multitenancy.Endpoints.Logging;
using Microsoft.Extensions.Logging;
using Fdw.Claims.Abstractions;
using Fdw.Services.Tenants;

namespace Fdw.Services.Multitenancy.Endpoints;

/// <summary>
/// Generic base endpoint for listing tenants.
/// </summary>
public abstract class ListTenantsEndpointBase : Endpoint<ListTenantsRequest, List<TenantDto>>
{
    /// <summary>Initializes a new instance of the <see cref="ListTenantsEndpointBase"/> class.</summary>
        private readonly ITenantProvider _tenantProvider;
    private readonly ISystemRoleConfiguration _systemRoleConfiguration;

    /// <summary>
    /// Gets the logger instance.
    /// </summary>
    protected ILogger<ListTenantsEndpointBase> EndpointLogger { get; }

    /// <summary>Initializes a new instance of the <see cref="ListTenantsEndpointBase"/> class.</summary>
    protected ListTenantsEndpointBase(ILogger<ListTenantsEndpointBase> logger, ITenantProvider tenantProvider, ISystemRoleConfiguration systemRoleConfiguration)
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
        Get("/tenants");
        ConfigureEndpoint();
    }

    /// <summary>
    /// Override to configure endpoint-specific settings (auth, summary, etc.).
    /// </summary>
    protected abstract void ConfigureEndpoint();

    /// <inheritdoc />
    public override async Task HandleAsync(ListTenantsRequest req, CancellationToken ct)
    {
        var isAdmin = _systemRoleConfiguration.IsPlatformAdmin(User);
        var userId = CallerClaims.UserId(User);

        if (req.IncludeDeleted && !isAdmin)
        {
            await Send.ResultAsync(TenantProblem.Of(
                Failure.From(TenantEndpointLog<ListTenantsEndpointBase>.DeletedTenantsRequirePlatformAdministrator(EndpointLogger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        if (req.IncludeUnselectable && !isAdmin)
        {
            await Send.ResultAsync(TenantProblem.Of(
                Failure.From(TenantEndpointLog<ListTenantsEndpointBase>.UnselectableTenantsRequirePlatformAdministrator(EndpointLogger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var tenantsResult = await GetTenants(userId, isAdmin, req, ct).ConfigureAwait(false);

        // Why a failure and not an empty list: "no tenants exist", "you belong to none" and "the read
        // failed" are three different facts, and only the first two are answerable with [].
        // Returning [] here fabricates an absence out of a failure, and the caller cannot tell
        // which it got -- a console draws "you have no tenants" over a database that has five.
        if (!tenantsResult.HasSucceeded(out var tenantsResultValue) || tenantsResultValue is null)
        {
            await Send.ResultAsync(TenantProblem.Of(tenantsResult.PassUp(), HttpContext)).ConfigureAwait(false);
            return;
        }

        var defaultTenant = !isAdmin && !string.IsNullOrEmpty(userId)
            ? await GetDefaultTenantId(userId, ct).ConfigureAwait(false)
            : Result<Guid?>.NoValue();
        if (!defaultTenant.HasSucceeded(out var defaultTenantId))
        {
            await Send.ResultAsync(TenantProblem.Of(defaultTenant.PassUp(), HttpContext)).ConfigureAwait(false);
            return;
        }

        var tenants = tenantsResultValue
            .Select(t => MapTenant(t, isAdmin, defaultTenantId))
            .ToList();

        if (req.IncludeDeleted)
        {
            var appended = await AppendDeleted(tenants, isAdmin, ct).ConfigureAwait(false);
            if (!appended.HasSucceeded(out _))
            {
                await Send.ResultAsync(TenantProblem.Of(appended.PassUp(), HttpContext)).ConfigureAwait(false);
                return;
            }
        }

        await Send.OkAsync(tenants, ct).ConfigureAwait(false);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IEnumerable<ITenant>>> AppendDeleted(List<TenantDto> tenants, bool isAdmin, CancellationToken ct)
    {
        var deleted = await _tenantProvider.GetDeleted(ct).ConfigureAwait(false);
        if (deleted.HasSucceeded(out var deletedValue) && deletedValue is { } found)
        {
            tenants.AddRange(found.Select(t =>
            {
                var dto = MapTenant(t, isAdmin);
                dto.IsDeleted = true;
                return dto;
            }));
        }

        return deleted;
    }

    /// <summary>
    /// Gets the list of tenants. Override to customize tenant filtering.
    /// </summary>
    /// <param name="userId">The caller's user id, when the caller states one.</param>
    /// <param name="isAdmin">Whether the caller is a platform administrator.</param>
    /// <param name="request">What the caller asked to be listed: inactive tenants, and (an administrator only) the tenants no one switches into.</param>
    /// <param name="ct">The cancellation token.</param>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected virtual async Task<Result<IEnumerable<ITenant>>> GetTenants(
        string? userId,
        bool isAdmin,
        ListTenantsRequest request,
        CancellationToken ct)
    {
        if (isAdmin)
        {
            var all = await _tenantProvider.Get(ct).ConfigureAwait(false);
            return !all.HasSucceeded(out var allValue) || allValue is not { } tenants
                ? all
                : Result<IEnumerable<ITenant>>.Succeeded(tenants
                    .Where(tenant => (request.IncludeInactive || tenant.IsActive) && (request.IncludeUnselectable || tenant.IsSelectable)).ToList());
        }

        if (string.IsNullOrEmpty(userId))
        {
            return Result<IEnumerable<ITenant>>.Succeeded(new List<ITenant>());
        }

        // Non-admin users get empty list by default.
        // Override this method to inject IUserTenantConfigurationProvider and call GetUserTenants.
        return Result<IEnumerable<ITenant>>.Succeeded(Array.Empty<ITenant>());
    }

    /// <summary>
    /// Gets the Id of the user's default tenant, for <see cref="TenantDto.IsDefault"/>. Override to read it.
    /// </summary>
    /// <param name="userId">The caller's user id.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The Id, no value when the user has no default tenant, or the failure of the read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected virtual Task<Result<Guid?>> GetDefaultTenantId(string userId, CancellationToken ct)
        => Task.FromResult(Result<Guid?>.NoValue());

    /// <summary>
    /// Maps a tenant entity to a DTO. Override to customize mapping.
    /// </summary>
    protected virtual TenantDto MapTenant(ITenant tenant, bool isAdmin, Guid? defaultTenantId = null)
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
            IsDefault = defaultTenantId.HasValue && defaultTenantId.Value == tenant.Id,
            ConnectionName = isAdmin ? tenant.ConnectionName : null,
            Theme = TenantThemeDto.FromTheme(tenant.Theme),
            AvailableRoles = tenant.AvailableRoles.ToList()
        };
    }
}
