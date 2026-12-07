using System;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>One workspace that owns a resource, as the owners route answers it (FDW-9475).</summary>
public class WorkspaceResourceOwnerDto
{
    /// <summary>Gets or sets the owning workspace's Id.</summary>
    public Guid WorkspaceId { get; set; }

    /// <summary>Gets or sets the owning workspace's name.</summary>
    public string WorkspaceName { get; set; } = string.Empty;

    /// <summary>Gets or sets the Id of the workspace's <c>Owns</c> row for the resource.</summary>
    public Guid AttachmentId { get; set; }
}
