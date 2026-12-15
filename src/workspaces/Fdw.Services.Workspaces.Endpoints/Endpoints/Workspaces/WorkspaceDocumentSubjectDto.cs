using System;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>What a workspace document is about: a kind of thing and its durable id (FDW-8981).</summary>
public class WorkspaceDocumentSubjectDto
{
    /// <summary>Gets or sets the kind of thing, as the document layer's link target kinds name it (for example <c>DataSet</c>).</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>Gets or sets the thing's durable id.</summary>
    public Guid Id { get; set; }
}
