using System;
using Fdw.Services.Workspaces;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>A resource attached to a workspace.</summary>
/// <remarks>
/// <c>ResourceType</c> is deliberately an open string, not a closed set. The kinds a host
/// understands are the domains it has referenced, so a client should treat this as a string with a
/// known-values list it refreshes, never as an exhaustive union.
/// </remarks>
public class WorkspaceResourceDto
{
    /// <summary>Gets or sets the attachment's logical identity.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the kind of resource attached.</summary>
    public string ResourceType { get; set; } = string.Empty;

    /// <summary>Gets or sets the attached resource's logical identity.</summary>
    public Guid ResourceId { get; set; }

    /// <summary>Gets or sets how the workspace relates to it: Owns, Uses or Produces.</summary>
    public string Relationship { get; set; } = string.Empty;

    /// <summary>Gets or sets where this resource came from when it was promoted into its workspace, or null when it never was (FDW-8984).</summary>
    public WorkspacePromotedFrom? PromotedFrom { get; set; }
}
