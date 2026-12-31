using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions.Creation;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Workspaces.Logging;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Workspaces;

/// <summary>Makes the workspace an organization asks for as its default, from the template it names, the way any other is created (FDW-3668).</summary>
/// <remarks>The workspace is written as the organization's tenant, which for a new tenant is not the one the caller acts in.</remarks>
public sealed class DefaultWorkspaceOfOrganization : ICreatedWith<NewOrganization>
{
    // Stated, not defaulted: a workspace the platform makes for an organization is visible to nobody else until someone opens it, and a closed workspace approves
    // nobody by itself (FDW-1060, FDW-1070).
    private const string StatusActive = "Active";
    private const string VisibilityPrivate = "Private";
    private const string JoinPolicyClosed = "Closed";
    private const string Purpose = "default workspace of a new organization";

    private readonly IWorkspaceWriter _workspaces;
    private readonly IWorkspaceTemplates _templates;
    private readonly IAuthenticationContextAccessor _authentication;
    private readonly ILogger<DefaultWorkspaceOfOrganization> _logger;

    /// <summary>Initializes a new instance of the <see cref="DefaultWorkspaceOfOrganization"/> class.</summary>
    /// <param name="workspaces">Makes workspaces.</param>
    /// <param name="templates">The templates a workspace is made from.</param>
    /// <param name="authentication">The authentication context the writes are made under.</param>
    /// <param name="logger">The logger.</param>
    public DefaultWorkspaceOfOrganization(
        IWorkspaceWriter workspaces, IWorkspaceTemplates templates, IAuthenticationContextAccessor authentication, ILogger<DefaultWorkspaceOfOrganization>? logger = null)
    {
        _workspaces = workspaces;
        _templates = templates;
        _authentication = authentication;
        _logger = logger ?? NullLogger<DefaultWorkspaceOfOrganization>.Instance;
    }

    /// <inheritdoc/>
    public string Part => OrganizationParts.DefaultWorkspace;

    /// <inheritdoc/>
    public int Order => 10;

    /// <inheritdoc/>
    /// <remarks>A template that is not there refuses the organization before anything is written.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Check(NewOrganization request, CancellationToken cancellationToken = default)
        => (await _templates.Choose(Asked(request), cancellationToken).ConfigureAwait(false)).WithoutValue();

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Make(NewOrganization request, Guid createdId, CancellationToken cancellationToken = default)
    {
        var requested = Requested(request, createdId);
        if (!requested.HasSucceeded(out var requestedValue) || requestedValue is not { } workspace) return requested.PassUp();

        using var acting = TenantActing.In(_authentication, request.TenantId, workspace.Configuration.OwnerUserId, Purpose, _logger);
        var template = await _templates.Choose(Asked(request), cancellationToken).ConfigureAwait(false);
        if (!template.HasSucceeded(out var templateValue) || templateValue is not { } chosen) return template.PassUp();

        _templates.Apply(chosen, workspace.Configuration);
        return (await _workspaces.Create(workspace, cancellationToken).ConfigureAwait(false)).WithoutValue();
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Remove(NewOrganization request, Guid createdId, CancellationToken cancellationToken = default)
    {
        var requested = Requested(request, createdId);
        if (!requested.HasSucceeded(out var requestedValue) || requestedValue is not { } workspace) return requested.PassUp();

        using var acting = TenantActing.In(_authentication, request.TenantId, workspace.Configuration.OwnerUserId, Purpose, _logger);
        return await _workspaces.Remove(workspace, cancellationToken).ConfigureAwait(false);
    }

    // The platform makes this workspace, so the template need not be one that is offered to people.
    private static WorkspaceTemplateRequest Asked(NewOrganization request) => new(request.Name, request.TenantId, request.DefaultWorkspace.Template, OfferedOnly: false);

    // The workspace is named after the organization that owns it, exactly: no slug, no 'Default' and no 'Workspace' (FDW-4186). A name another workspace of the tenant
    // already has is refused by the unique index on (Name, TenantId), not renamed here.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Result<NewWorkspace> Requested(NewOrganization organization, Guid organizationId)
    {
        if (organization.DefaultWorkspaceId is not { } workspaceId)
            return Failure.From(DefaultWorkspaceLog<DefaultWorkspaceOfOrganization>.WorkspaceIdNotStated(_logger, organization.Name));

        var workspace = new WorkspaceConfiguration { Id = workspaceId, Implementation = WorkspaceConfigurationProvider.ImplementationName };
        workspace.CreateDate = DateTimeOffset.UtcNow;
        workspace.OwnerUserId = organization.DefaultWorkspace.OwnerUserId;
        workspace.Name = organization.Name;
        workspace.DisplayName = organization.Name;
        workspace.Description = string.Concat("The data sets, pipelines and data stores that ", organization.Name, " owns.");
        workspace.Purpose = string.Concat("Where the things that ", organization.Name, " owns are found.");
        workspace.Status = StatusActive;
        workspace.Visibility = VisibilityPrivate;
        workspace.JoinPolicy = JoinPolicyClosed;
        workspace.OrganizationId = organizationId;
        workspace.TenantId = organization.TenantId;
        return Result<NewWorkspace>.Succeeded(new NewWorkspace(workspace));
    }
}
