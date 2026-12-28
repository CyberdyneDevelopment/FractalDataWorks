using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Abstractions.Creation;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Users.Configuration;
using Fdw.Services.Users.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Users.Services;

/// <summary>Gives a new organization its starting roles, copied from another organization of the tenant, and its first administrator (FDW-1758).</summary>
public sealed class AdministratorOfOrganization : ICreatedWith<NewOrganization>
{
    private readonly IOrganizationConfigurationProvider _organizations;
    private readonly IOrganizationBootstrap _bootstrap;
    private readonly IUserConfigurationProvider _users;
    private readonly ITenantAccess _access;
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="AdministratorOfOrganization"/> class.</summary>
    /// <param name="organizations">Reads the organization whose roles are copied.</param>
    /// <param name="bootstrap">Copies roles, gives the role, and removes both.</param>
    /// <param name="users">Answers whether the person has an account.</param>
    /// <param name="access">Answers whether the person may act in the tenant.</param>
    /// <param name="logger">The logger.</param>
    public AdministratorOfOrganization(
        IOrganizationConfigurationProvider organizations, IOrganizationBootstrap bootstrap, IUserConfigurationProvider users, ITenantAccess access,
        ILogger<AdministratorOfOrganization>? logger = null)
    {
        _organizations = organizations;
        _bootstrap = bootstrap;
        _users = users;
        _access = access;
        _logger = logger ?? NullLogger<AdministratorOfOrganization>.Instance;
    }

    /// <inheritdoc/>
    public string Part => OrganizationParts.Administrator;

    /// <inheritdoc/>
    public int Order => 20;

    /// <inheritdoc/>
    public async Task<IGenericResult> Check(NewOrganization request, CancellationToken cancellationToken = default)
    {
        if (request.Administrator is not { } administrator || string.IsNullOrWhiteSpace(administrator.RoleName))
            return GenericResult.Failure(OrganizationAdministratorLog.FounderRoleNameRequired(_logger));

        // A failed read is passed up with its own code; only an account that is not there answers AdministratorNotFound (FDW-8952).
        var person = (await _users.Get(administrator.UserId, cancellationToken).ConfigureAwait(false)).WhenAbsent(
            () => GenericResult<IUserImplementationConfiguration>.Failure(OrganizationAdministratorLog.AdministratorNotFound(_logger, administrator.UserId)));
        if (person.IsFailure)
            return person;

        // The platform's one answer to "may this person act in this tenant", the one sign-in and the tenant switch use, so a membership seeded under another name, or the
        // global tenant's members, count.
        var access = await _access.ValidateTenantAccess(request.TenantId, administrator.UserId.ToString(), cancellationToken).ConfigureAwait(false);
        if (access.IsFailure)
            return access;

        if (!access.Value)
            return GenericResult.Failure(OrganizationAdministratorLog.AdministratorNotInTenant(_logger, administrator.UserId, request.TenantId));

        // As for the administrator: a failed read keeps its own code, and only an organization that is not there answers TemplateNotFound.
        var template = (await _organizations.Get(administrator.CopyRolesFrom, cancellationToken).ConfigureAwait(false)).WhenAbsent(
            () => GenericResult<IOrganizationImplementationConfiguration>.Failure(OrganizationAdministratorLog.TemplateNotFound(_logger, administrator.CopyRolesFrom)));
        if (template.IsFailure)
            return template;

        return template.Value!.TenantId == request.TenantId
            ? GenericResult.Success()
            : GenericResult.Failure(OrganizationAdministratorLog.TemplateInOtherTenant(_logger, request.TenantId, administrator.CopyRolesFrom));
    }

    /// <inheritdoc/>
    public async Task<IGenericResult> Make(NewOrganization request, Guid createdId, CancellationToken cancellationToken = default)
    {
        if (request.Administrator is not { } administrator)
            return GenericResult.Failure(OrganizationAdministratorLog.FounderRoleNameRequired(_logger));

        var copied = await _bootstrap.CopyRoles(request.TenantId, administrator.CopyRolesFrom, createdId, cancellationToken).ConfigureAwait(false);
        if (copied.IsFailure)
        {
            OrganizationAdministratorLog.RolesNotCopied(_logger, administrator.CopyRolesFrom, createdId, copied.FailureReason().Message);
            return copied;
        }

        var given = await _bootstrap.GiveRole(request.TenantId, createdId, administrator.UserId, administrator.RoleName, cancellationToken).ConfigureAwait(false);
        if (given.IsFailure)
        {
            OrganizationAdministratorLog.RoleNotGiven(_logger, administrator.UserId, administrator.RoleName, createdId, given.FailureReason().Message);
            return given;
        }

        OrganizationAdministratorLog.Set(_logger, createdId, request.TenantId, administrator.UserId, administrator.RoleName);
        return GenericResult.Success();
    }

    /// <inheritdoc/>
    public Task<IGenericResult> Remove(NewOrganization request, Guid createdId, CancellationToken cancellationToken = default)
        => _bootstrap.Clear(request.TenantId, createdId, cancellationToken);
}
