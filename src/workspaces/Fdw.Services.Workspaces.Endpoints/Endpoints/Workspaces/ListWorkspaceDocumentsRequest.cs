using System;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Lists the documents of a workspace (FDW-8981), optionally those about one thing.</summary>
public class ListWorkspaceDocumentsRequest
{
    /// <summary>Gets or sets the workspace's name, from the route.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the kind of thing the documents are about; sent with <see cref="SubjectId"/> or not at all.</summary>
    public string? SubjectKind { get; set; }

    /// <summary>Gets or sets the durable id of the thing the documents are about; sent with <see cref="SubjectKind"/> or not at all.</summary>
    public Guid? SubjectId { get; set; }
}
