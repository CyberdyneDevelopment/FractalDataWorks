using System;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>One item of a promotion: a kind and the item's Id.</summary>
public class PromoteWorkspaceItemRequest
{
    /// <summary>Gets or sets the item's kind, a name in the workspace resource kinds.</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>Gets or sets the item's Id.</summary>
    public Guid Id { get; set; }
}
