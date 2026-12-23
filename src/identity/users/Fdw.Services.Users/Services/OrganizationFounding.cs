using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Users.Configuration;
using Fdw.Services.Users.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Users.Services;

/// <summary>
/// Makes an organization together with, when the setting <c>FoundingMakesDefaultWorkspace</c> is on, its own default workspace, its starting
/// roles and its first administrator (FDW-1758, FDW-3668, FDW-4600). With the setting off the organization names no workspace and none is made.
/// </summary>
public sealed class OrganizationFounding : IOrganizationFounding
{
    private readonly IOrganizationWriter _organizations;
    private readonly IDefaultWorkspaceFounding _defaultWorkspaces;
    private readonly IWorkspaceFoundingPolicy _policy;
    private readonly IOrganizationConfigurationProvider _provider;
    private readonly IOrganizationBootstrap _bootstrap;
    private readonly IUserConfigurationProvider _users;
    private readonly ITenantProvider _tenants;
    private readonly ITenantAccess _access;
    private readonly ILogger<OrganizationFounding> _logger;

    /// <summary>Initializes a new instance of the <see cref="OrganizationFounding"/> class.</summary>
    /// <param name="organizations">Makes and removes the organization.</param>
    /// <param name="defaultWorkspaces">Makes and removes the organization's default workspace.</param>
    /// <param name="policy">Says whether founding makes a default workspace.</param>
    /// <param name="provider">Reads the organization whose roles are copied.</param>
    /// <param name="bootstrap">Copies the roles and gives the first administrator theirs.</param>
    /// <param name="users">Finds the first administrator's account.</param>
    /// <param name="tenants">Reads the tenant the organization is made in.</param>
    /// <param name="access">Answers whether the first administrator may act in the tenant.</param>
    /// <param name="logger">The logger.</param>
    public OrganizationFounding(
        IOrganizationWriter organizations,
        IDefaultWorkspaceFounding defaultWorkspaces,
        IWorkspaceFoundingPolicy policy,
        IOrganizationConfigurationProvider provider,
        IOrganizationBootstrap bootstrap,
        IUserConfigurationProvider users,
        ITenantProvider tenants,
        ITenantAccess access,
        ILogger<OrganizationFounding>? logger)
    {
        _organizations = organizations;
        _defaultWorkspaces = defaultWorkspaces;
        _policy = policy;
        _provider = provider;
        _bootstrap = bootstrap;
        _users = users;
        _tenants = tenants;
        _access = access;
        _logger = logger ?? NullLogger<OrganizationFounding>.Instance;
    }

    /// <inheritdoc />
    public async Task<IGenericResult<Guid>> Found(
        NewOrganization organization, Guid copyRolesFrom, Guid administratorId, string roleName, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(roleName))
            return GenericResult<Guid>.Failure(OrganizationFoundingLog.FounderRoleNameRequired(_logger));

        var checkedInput = await Check(organization.TenantId, copyRolesFrom, administratorId, cancellationToken).ConfigureAwait(false);
        if (checkedInput.IsFailure)
        {
            return checkedInput.ToNewResult<Guid>();
        }

        // Judged before anything is made: whether this founding makes the default workspace. No setting row, host or option stating it is a coded failure.
        var makesWorkspace = await _policy.FoundingMakesDefaultWorkspace(cancellationToken).ConfigureAwait(false);
        if (makesWorkspace.IsFailure)
        {
            return makesWorkspace.ToNewResult<Guid>();
        }

        // The workspace's durable id is stated here, by the founding that makes the workspace, and written on the organization row as given.
        Guid? workspaceId = makesWorkspace.Value ? Guid.CreateVersion7() : null;
        var made = await _organizations.Create(organization with { DefaultWorkspaceId = workspaceId }, cancellationToken).ConfigureAwait(false);
        if (made.IsFailure)
        {
            return made;
        }

        var organizationId = made.Value;
        var workspaced = await FoundDefaultWorkspace(organization, organizationId, workspaceId, administratorId, cancellationToken).ConfigureAwait(false);
        if (!workspaced.IsSuccess)
        {
            await Undo(organization.TenantId, organizationId, null, cancellationToken).ConfigureAwait(false);
            return workspaced.ToNewResult<Guid>();
        }

        var workspace = workspaced.Value;

        var copied = await _bootstrap.CopyRoles(organization.TenantId, copyRolesFrom, organizationId, cancellationToken).ConfigureAwait(false);
        if (copied.IsFailure)
        {
            OrganizationFoundingLog.RolesNotCopied(_logger, copyRolesFrom, organizationId, copied.CurrentMessage);
            await Undo(organization.TenantId, organizationId, workspace, cancellationToken).ConfigureAwait(false);
            return copied.ToNewResult<Guid>();
        }

        var given = await _bootstrap.GiveRole(organization.TenantId, organizationId, administratorId, roleName, cancellationToken).ConfigureAwait(false);
        if (given.IsFailure)
        {
            OrganizationFoundingLog.RoleNotGiven(_logger, administratorId, roleName, organizationId, given.CurrentMessage);
            await Undo(organization.TenantId, organizationId, workspace, cancellationToken).ConfigureAwait(false);
            return given.ToNewResult<Guid>();
        }

        OrganizationFoundingLog.Founded(_logger, organizationId, organization.TenantId, administratorId, roleName);
        return made;
    }

    // What is shown before anything is written: the first administrator has an account and may act in the tenant, and the organization whose
    // roles are copied belongs to the same tenant.
    private async Task<IGenericResult> Check(Guid tenantId, Guid copyRolesFrom, Guid administratorId, CancellationToken cancellationToken)
    {
        // A failed read is passed up with its own code; only an account that is not there answers AdministratorNotFound (FDW-8952).
        var person = (await _users.Get(administratorId, cancellationToken).ConfigureAwait(false)).WhenAbsent(
            () => GenericResult<IUserImplementationConfiguration>.Failure(OrganizationFoundingLog.AdministratorNotFound(_logger, administratorId)));
        if (person.IsFailure)
        {
            return person;
        }

        // Why the tenant provider and not a lookup of the membership by name: it is the platform's one answer to "may this person act in this
        // tenant", the one sign-in and the tenant switch use, so a membership seeded under another name, or the global tenant's members, count.
        var access = await _access.ValidateTenantAccess(tenantId, administratorId.ToString(), cancellationToken).ConfigureAwait(false);
        if (!access.IsSuccess || !access.Value)
        {
            return GenericResult.Failure(OrganizationFoundingLog.AdministratorNotInTenant(_logger, administratorId, tenantId));
        }

        // As for the administrator: a failed read keeps its own code, and only an organization that is not there answers TemplateNotFound.
        var template = (await _provider.Get(copyRolesFrom, cancellationToken).ConfigureAwait(false)).WhenAbsent(
            () => GenericResult<IOrganizationImplementationConfiguration>.Failure(OrganizationFoundingLog.TemplateNotFound(_logger, copyRolesFrom)));
        if (template.IsFailure)
        {
            return template;
        }

        return template.Value!.TenantId == tenantId
            ? GenericResult.Success()
            : GenericResult.Failure(OrganizationFoundingLog.TemplateInOtherTenant(_logger, tenantId, copyRolesFrom));
    }

    // Makes the organization's own default workspace, the workspace the new organization row names, owned by the first administrator
    // (FDW-3668). With the setting off there is no workspace id and nothing is made (FDW-4600). A failure is logged here; the caller removes
    // the organization.
    private async Task<IGenericResult<NewDefaultWorkspace?>> FoundDefaultWorkspace(
        NewOrganization organization, Guid organizationId, Guid? workspaceId, Guid administratorId, CancellationToken cancellationToken)
    {
        if (workspaceId is not { } id)
        {
            return GenericResult<NewDefaultWorkspace?>.Success(null);
        }

        var tenant = await _tenants.Get(organization.TenantId, cancellationToken).ConfigureAwait(false);
        if (!tenant.IsSuccess || tenant.Value is not { } owner)
        {
            return GenericResult<NewDefaultWorkspace?>.Failure(OrganizationFoundingLog.DefaultWorkspaceNotMade(_logger, organizationId, tenant.CurrentMessage));
        }

        var request = new NewDefaultWorkspace(
            id, organization.TenantId, organization.IsDefault ? owner.DisplayName : organization.Name, organizationId, administratorId);
        var founded = await _defaultWorkspaces.Found(request, cancellationToken).ConfigureAwait(false);
        if (founded.IsFailure)
        {
            OrganizationFoundingLog.DefaultWorkspaceNotMade(_logger, organizationId, founded.CurrentMessage);
            return founded.ToNewResult<NewDefaultWorkspace?>();
        }

        return GenericResult<NewDefaultWorkspace?>.Success(request);
    }

    // Removes what Found made, newest first: the roles and members, the default workspace when it was made, then the organization. Each failure
    // is logged as critical and does not stop the next removal, so as little as possible is left behind.
    private async Task Undo(Guid tenantId, Guid organizationId, NewDefaultWorkspace? workspace, CancellationToken cancellationToken)
    {
        var cleared = await _bootstrap.Clear(tenantId, organizationId, cancellationToken).ConfigureAwait(false);
        if (cleared.IsFailure)
        {
            OrganizationFoundingLog.NotUndone(_logger, organizationId, "roles and members", cleared.CurrentMessage);
        }

        if (workspace is not null)
        {
            var removedWorkspace = await _defaultWorkspaces.Remove(workspace, cancellationToken).ConfigureAwait(false);
            if (removedWorkspace.IsFailure)
            {
                OrganizationFoundingLog.NotUndone(_logger, organizationId, "default workspace " + workspace.WorkspaceId, removedWorkspace.CurrentMessage);
            }
        }

        var removed = await _organizations.Delete(organizationId, cancellationToken).ConfigureAwait(false);
        if (removed.IsFailure)
        {
            OrganizationFoundingLog.NotUndone(_logger, organizationId, "organization", removed.CurrentMessage);
        }
    }
}
