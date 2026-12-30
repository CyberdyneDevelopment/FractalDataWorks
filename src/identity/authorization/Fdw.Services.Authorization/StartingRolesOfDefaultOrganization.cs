using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Abstractions.Creation;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Authorization.Configuration;
using Fdw.Services.Authorization.Logging;
using Fdw.Services.Multitenancy.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Authorization;

/// <summary>Gives a new tenant's default organization a copy of the roles of the global tenant's default organization (FDW-10579).</summary>
/// <remarks>
/// The platform makes the copy, so the caller need not hold what the roles carry; nobody is given a role here. The rows are written as the new tenant, which is not
/// the one the caller acts in.
/// </remarks>
public sealed class StartingRolesOfDefaultOrganization : ICreatedWith<NewOrganization>
{
    private const string Purpose = "starting roles of a new tenant";

    private readonly IOrganizationConfigurationProvider _organizations;
    private readonly OrganizationRoleRows _roles;
    private readonly IAuthenticationContextAccessor _authentication;
    private readonly ILogger<StartingRolesOfDefaultOrganization> _logger;

    /// <summary>Initializes a new instance of the <see cref="StartingRolesOfDefaultOrganization"/> class.</summary>
    /// <param name="organizations">Reads the organizations.</param>
    /// <param name="roles">Reads and writes the roles of organizations.</param>
    /// <param name="authentication">The authentication context the writes are made under.</param>
    /// <param name="logger">The logger.</param>
    public StartingRolesOfDefaultOrganization(
        IOrganizationConfigurationProvider organizations, IOrganizationRoleConfigurationProvider roles, IAuthenticationContextAccessor authentication,
        ILogger<StartingRolesOfDefaultOrganization>? logger = null)
    {
        _organizations = organizations;
        _authentication = authentication;
        _logger = logger ?? NullLogger<StartingRolesOfDefaultOrganization>.Instance;
        _roles = new OrganizationRoleRows(roles, _logger);
    }

    /// <inheritdoc/>
    public string Part => OrganizationParts.StartingRoles;

    /// <inheritdoc/>
    public int Order => 15;

    /// <inheritdoc/>
    /// <remarks>A global tenant without roles to copy refuses the tenant before anything is written.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Check(NewOrganization request, CancellationToken cancellationToken = default)
        => (await Source(cancellationToken).ConfigureAwait(false)).WithoutValue();

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Make(NewOrganization request, Guid createdId, CancellationToken cancellationToken = default)
    {
        var source = await Source(cancellationToken).ConfigureAwait(false);
        if (!source.HasSucceeded(out var sourceValue) || sourceValue is not { } roles) return source.PassUp();

        using var acting = TenantActing.In(_authentication, request.TenantId, request.DefaultWorkspace.OwnerUserId, Purpose, _logger);
        var copied = await _roles.Copy(roles, createdId, cancellationToken).ConfigureAwait(false);
        if (!copied.IsSuccess) return copied;

        OrganizationBootstrapLog<StartingRolesOfDefaultOrganization>.StartingRolesGiven(_logger, createdId, request.TenantId, roles.Count);
        return Result.Succeeded();
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Remove(NewOrganization request, Guid createdId, CancellationToken cancellationToken = default)
    {
        using var acting = TenantActing.In(_authentication, request.TenantId, request.DefaultWorkspace.OwnerUserId, Purpose, _logger);
        return await _roles.Remove(createdId, cancellationToken).ConfigureAwait(false);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<IOrganizationRoleImplementationConfiguration>>> Source(CancellationToken cancellationToken)
    {
        var organization = await _organizations.GetDefault(PlatformTenants.GlobalTenant, cancellationToken).ConfigureAwait(false);
        if (!organization.HasSucceeded(out var organizationValue) || organizationValue is not { } home)
            return organization.PassUp<IReadOnlyList<IOrganizationRoleImplementationConfiguration>>();

        var read = await _roles.Of(home.Id, cancellationToken).ConfigureAwait(false);
        return read.HasSucceeded(out var readValue) && readValue is { Count: 0 }
            ? Failure.From(OrganizationBootstrapLog<StartingRolesOfDefaultOrganization>.NoStartingRoles(_logger, home.Id))
            : read;
    }
}
