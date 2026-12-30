using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Documents.Abstractions;
using Fdw.Results;

namespace Fdw.Services.Workspaces;

/// <summary>
/// A workspace's documents (FDW-8981), kept in the organization's document record layer and file store: nothing here is a second document table.
/// </summary>
/// <remarks>
/// <para>
/// It does not judge the caller, as <c>IDocumentStores</c> does not: the caller asks <see cref="IWorkspaceAccessPolicy"/> about each workspace first (write standing for
/// <see cref="Upload"/> and <see cref="Delete"/>, read standing for <see cref="List"/>, <see cref="Count"/> and <see cref="Content"/>) and passes the workspaces that
/// answered yes. A document belongs to a workspace by a link of the workspace link kind (<c>WorkspaceDocumentSettings.WorkspaceLinkKind</c>) to the workspace, and is
/// about a thing by a link of the subject link kind; one that was deleted is not listed or counted.
/// </para>
/// <para>
/// Every failure of the layer or the store is passed up with its own code: no assignment for DocumentRecords or Documents, a definition that is not configured, a
/// revision conflict (never retried), a file over the limit.
/// </para>
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IWorkspaceDocuments
{
    /// <summary>Adds a file to a workspace: the record, the bytes, the media row and the links.</summary>
    /// <param name="workspace">The workspace, which the caller may change.</param>
    /// <param name="upload">The file. Its content stream is disposed by the upload once the file store is asked to store it, whatever the store answers; a refusal before then leaves it open.</param>
    /// <param name="cancellationToken">Cancels the upload.</param>
    /// <returns>The document as it is listed, or the failure that stopped it; nothing is left stored after a failure that this service can undo, and the failure says when it could not.</returns>
    Task<Result<WorkspaceDocumentItem>> Upload(IWorkspaceImplementationConfiguration workspace, WorkspaceDocumentUpload upload, CancellationToken cancellationToken = default);

    /// <summary>Lists the documents of one or several workspaces as one list, newest upload first, documents uploaded at the same time by document id.</summary>
    /// <param name="workspaces">The workspaces the caller may read; a workspace of another organization is read from that organization's records.</param>
    /// <param name="subject">What the documents must be about; null lists every document of the workspaces.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The documents, each saying which workspace it belongs to; empty when there are none.</returns>
    Task<Result<IReadOnlyList<WorkspaceDocumentItem>>> List(
        IReadOnlyList<IWorkspaceImplementationConfiguration> workspaces, WorkspaceDocumentSubject? subject, CancellationToken cancellationToken = default);

    /// <summary>Counts a workspace's documents.</summary>
    /// <param name="workspace">The workspace, which the caller may read.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>How many documents it has, those deleted not counted.</returns>
    Task<Result<int>> Count(IWorkspaceImplementationConfiguration workspace, CancellationToken cancellationToken = default);

    /// <summary>Reads a document's file.</summary>
    /// <param name="workspace">The workspace, which the caller may read.</param>
    /// <param name="documentId">The document's public id.</param>
    /// <param name="range">The range wanted; null for the whole file. A store that does not declare ranged reads answers the whole file.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The file, which the caller disposes, or a failure coded <c>DocumentRecordNotFound</c> when the workspace has no such document.</returns>
    Task<Result<WorkspaceDocumentContent>> Content(
        IWorkspaceImplementationConfiguration workspace, Guid documentId, DocumentRange? range, CancellationToken cancellationToken = default);

    /// <summary>Deletes a document: its file is removed from the store and its record is retired in the layer.</summary>
    /// <param name="workspace">The workspace, which the caller may change.</param>
    /// <param name="documentId">The document's public id.</param>
    /// <param name="cancellationToken">Cancels the delete.</param>
    /// <returns>Success, or a failure coded <c>DocumentRecordNotFound</c> when the workspace has no such document, or the layer's or the store's own.</returns>
    Task<Result> Delete(IWorkspaceImplementationConfiguration workspace, Guid documentId, CancellationToken cancellationToken = default);
}
