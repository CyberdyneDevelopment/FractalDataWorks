using System;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Names one document of a workspace by the route (FDW-8981): to read its file, or to delete it.</summary>
public class WorkspaceDocumentRouteRequest
{
    /// <summary>Gets or sets the workspace's name, from the route.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the document's public id, from the route.</summary>
    public Guid Id { get; set; }
}
