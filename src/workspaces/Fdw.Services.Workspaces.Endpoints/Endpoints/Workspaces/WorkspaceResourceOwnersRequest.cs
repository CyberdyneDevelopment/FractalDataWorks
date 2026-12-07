using System;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Addresses one resource whose owning workspaces are asked for (FDW-9475).</summary>
public class WorkspaceResourceOwnersRequest
{
    /// <summary>Gets or sets the resource's kind, a <c>WorkspaceResourceKinds</c> name.</summary>
    public string ResourceType { get; set; } = string.Empty;

    /// <summary>Gets or sets the resource's durable Id.</summary>
    public Guid ResourceId { get; set; }
}
