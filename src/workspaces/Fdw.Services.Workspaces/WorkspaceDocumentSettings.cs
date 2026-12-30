namespace Fdw.Services.Workspaces;

/// <summary>
/// The names and the size limit a workspace's documents are kept under (FDW-8981).
/// </summary>
/// <remarks>
/// Configuration, never code: the defaults are the workspace service type option's declared defaults (<c>DocumentType</c>, <c>DocumentState</c>, <c>RemovedDocumentState</c>,
/// <c>WorkspaceLinkKind</c>, <c>SubjectLinkKind</c>, <c>DocumentFileType</c>, <c>DocumentMaxBytes</c>), a host changes one at registration with
/// <c>ServiceTypeDefaults.Override</c>, and a value stated under <c>Workspaces:Default</c> wins. A name says which definition applies, never a definition: the platform's
/// document type, workflow stage and link kind rows (databases-seed, <c>DocumentRecordsDb</c>) carry the same names, and one that is missing or states another
/// document type is refused on upload by the layer's own <c>DocumentDefinitionNotConfigured</c>.
/// </remarks>
public sealed class WorkspaceDocumentSettings
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceDocumentSettings"/> class.</summary>
    /// <param name="documentType">The document type code a workspace document is saved as.</param>
    /// <param name="documentState">The workflow stage code a new workspace document starts in; a stage of the document type.</param>
    /// <param name="removedDocumentState">The workflow stage code a deleted workspace document is moved to; a stage of the document type.</param>
    /// <param name="workspaceLinkKind">The link kind code of the link that makes a document belong to a workspace.</param>
    /// <param name="subjectLinkKind">The link kind code of the link that makes a document about a thing.</param>
    /// <param name="documentFileType">The file type its file is recorded as in the stored media.</param>
    /// <param name="documentMaxBytes">The largest file accepted, in bytes; 0 means no limit.</param>
    public WorkspaceDocumentSettings(
        string documentType, string documentState, string removedDocumentState, string workspaceLinkKind, string subjectLinkKind, string documentFileType, long documentMaxBytes)
    {
        DocumentType = documentType;
        DocumentState = documentState;
        RemovedDocumentState = removedDocumentState;
        WorkspaceLinkKind = workspaceLinkKind;
        SubjectLinkKind = subjectLinkKind;
        DocumentFileType = documentFileType;
        DocumentMaxBytes = documentMaxBytes;
    }

    /// <summary>Gets the document type code a workspace document is saved as.</summary>
    public string DocumentType { get; }

    /// <summary>Gets the workflow stage code a new workspace document starts in.</summary>
    public string DocumentState { get; }

    /// <summary>Gets the workflow stage code a deleted workspace document is moved to.</summary>
    public string RemovedDocumentState { get; }

    /// <summary>Gets the link kind code of the link that makes a document belong to a workspace.</summary>
    public string WorkspaceLinkKind { get; }

    /// <summary>Gets the link kind code of the link that makes a document about a thing.</summary>
    public string SubjectLinkKind { get; }

    /// <summary>Gets the file type its file is recorded as in the stored media.</summary>
    public string DocumentFileType { get; }

    /// <summary>Gets the largest file accepted, in bytes; 0 means no limit.</summary>
    public long DocumentMaxBytes { get; }

    /// <summary>Gets whether a size limit is stated: <see cref="DocumentMaxBytes"/> other than 0.</summary>
    public bool HasSizeLimit => DocumentMaxBytes != 0;
}
