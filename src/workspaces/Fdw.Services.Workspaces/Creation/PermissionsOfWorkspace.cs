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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> Check(NewWorkspace request, CancellationToken cancellationToken = default)
        => Task.FromResult<Result>(Result.Succeeded());

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> Make(NewWorkspace request, Guid createdId, CancellationToken cancellationToken = default)
        => permissions.Create(createdId, request.Configuration.Name, cancellationToken);

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> Remove(NewWorkspace request, Guid createdId, CancellationToken cancellationToken = default)
        => permissions.Remove(createdId, cancellationToken);
}
