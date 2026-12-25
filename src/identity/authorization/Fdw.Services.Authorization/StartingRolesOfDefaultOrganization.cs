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
    private readonly ILogger _logger;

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
    public async Task<IGenericResult> Check(NewOrganization request, CancellationToken cancellationToken = default)
        => await Source(cancellationToken).ConfigureAwait(false);

    /// <inheritdoc/>
    public async Task<IGenericResult> Make(NewOrganization request, Guid createdId, CancellationToken cancellationToken = default)
    {
        var source = await Source(cancellationToken).ConfigureAwait(false);
        if (source.IsFailure || source.Value is not { } roles) return source;

        using var acting = TenantActing.In(_authentication, request.TenantId, request.DefaultWorkspace.OwnerUserId, Purpose, _logger);
        var copied = await _roles.Copy(roles, createdId, cancellationToken).ConfigureAwait(false);
        if (copied.IsFailure) return copied;

        OrganizationBootstrapLog.StartingRolesGiven(_logger, createdId, request.TenantId, roles.Count);
        return GenericResult.Success();
    }

    /// <inheritdoc/>
    public async Task<IGenericResult> Remove(NewOrganization request, Guid createdId, CancellationToken cancellationToken = default)
    {
        using var acting = TenantActing.In(_authentication, request.TenantId, request.DefaultWorkspace.OwnerUserId, Purpose, _logger);
        return await _roles.Remove(createdId, cancellationToken).ConfigureAwait(false);
    }

    private async Task<IGenericResult<IReadOnlyList<IOrganizationRoleImplementationConfiguration>>> Source(CancellationToken cancellationToken)
    {
        var organization = await _organizations.GetDefault(PlatformTenants.GlobalTenant, cancellationToken).ConfigureAwait(false);
        if (organization.IsFailure || organization.Value is not { } home)
            return organization.ToNewResult<IReadOnlyList<IOrganizationRoleImplementationConfiguration>>();

        var read = await _roles.Of(home.Id, cancellationToken).ConfigureAwait(false);
        return read.IsSuccess && read.Value is { Count: 0 }
            ? GenericResult<IReadOnlyList<IOrganizationRoleImplementationConfiguration>>.Failure(OrganizationBootstrapLog.NoStartingRoles(_logger, home.Id))
            : read;
    }
}
