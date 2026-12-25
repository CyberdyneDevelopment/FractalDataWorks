using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions.Creation;

namespace Fdw.Services.Workspaces;

/// <summary>Makes the permissions of a new workspace (FDW-937).</summary>
/// <param name="permissions">Makes and removes a workspace's permissions.</param>
public sealed class PermissionsOfWorkspace(IWorkspacePermissions permissions) : ICreatedWith<NewWorkspace>
{
    /// <inheritdoc/>
    public string Part => WorkspaceParts.Permissions;

    /// <inheritdoc/>
    public int Order => 10;

    /// <inheritdoc/>
    public Task<IGenericResult> Check(NewWorkspace request, CancellationToken cancellationToken = default)
        => Task.FromResult<IGenericResult>(GenericResult.Success());

    /// <inheritdoc/>
    public Task<IGenericResult> Make(NewWorkspace request, Guid createdId, CancellationToken cancellationToken = default)
        => permissions.Create(createdId, request.Configuration.Name, cancellationToken);

    /// <inheritdoc/>
    public Task<IGenericResult> Remove(NewWorkspace request, Guid createdId, CancellationToken cancellationToken = default)
        => permissions.Remove(createdId, cancellationToken);
}
