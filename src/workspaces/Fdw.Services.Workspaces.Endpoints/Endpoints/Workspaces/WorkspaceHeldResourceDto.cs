using System;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>One resource a workspace holds, as the resources route lists it (FDW-9475).</summary>
public class WorkspaceHeldResourceDto
{
    /// <summary>Gets or sets the attachment's Id: the workspace's resource row, which detaching it takes.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the kind of resource held, a <c>WorkspaceResourceKinds</c> name.</summary>
    public string ResourceType { get; set; } = string.Empty;

    /// <summary>Gets or sets the held resource's durable Id.</summary>
    public Guid ResourceId { get; set; }

    /// <summary>Gets or sets the label the attachment carries.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets how the workspace holds it: Owns, Uses or Produces.</summary>
    public string Relationship { get; set; } = string.Empty;

    /// <summary>Gets or sets when it was attached.</summary>
    public DateTimeOffset AttachedAt { get; set; }

    /// <summary>Gets or sets the user who attached it.</summary>
    public Guid AttachedByUserId { get; set; }
}
