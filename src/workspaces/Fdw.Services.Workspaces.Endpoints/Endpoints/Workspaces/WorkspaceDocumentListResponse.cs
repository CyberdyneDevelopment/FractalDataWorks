using System.Collections.Generic;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>The documents of a workspace (FDW-8981), newest upload first.</summary>
public class WorkspaceDocumentListResponse
{
    /// <summary>Gets or sets the documents.</summary>
    public IList<WorkspaceDocumentResponse> Items { get; set; } = [];
}
