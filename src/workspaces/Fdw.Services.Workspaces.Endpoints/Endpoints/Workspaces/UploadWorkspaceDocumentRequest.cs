using System;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Adds a document to a workspace (FDW-8981). The request is a multipart form: these fields, and exactly one file.</summary>
public class UploadWorkspaceDocumentRequest
{
    /// <summary>Gets or sets the workspace's name, from the route.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the title the document is listed under; required, never taken from the file's name.</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>Gets or sets the kind of thing the document is about (for example <c>DataSet</c>); sent with <see cref="SubjectId"/> or not at all.</summary>
    public string? SubjectKind { get; set; }

    /// <summary>Gets or sets the durable id of the thing the document is about; sent with <see cref="SubjectKind"/> or not at all.</summary>
    public Guid? SubjectId { get; set; }
}
