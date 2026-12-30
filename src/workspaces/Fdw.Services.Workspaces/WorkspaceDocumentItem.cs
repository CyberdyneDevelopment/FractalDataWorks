using System;
using System.Collections.Generic;

namespace Fdw.Services.Workspaces;

/// <summary>One document of a workspace as it is listed (FDW-8981): what it is, how large, who holds it and what it is about.</summary>
/// <param name="Id">The document's public id (a UUIDv7 the workspace document service set).</param>
/// <param name="Title">The document's title.</param>
/// <param name="Length">The size of its file in bytes.</param>
/// <param name="ContentHash">The hash of its file's content as the document record layer holds it.</param>
/// <param name="UploadedAt">When it was uploaded.</param>
/// <param name="WorkspaceId">The durable id of the workspace it belongs to.</param>
/// <param name="WorkspaceName">The name of the workspace it belongs to, so a read across several workspaces says which one each came from.</param>
/// <param name="Subjects">What it is about; empty when it is about nothing.</param>
public sealed record WorkspaceDocumentItem(
    Guid Id,
    string Title,
    long Length,
    string ContentHash,
    DateTimeOffset UploadedAt,
    Guid WorkspaceId,
    string WorkspaceName,
    IReadOnlyList<WorkspaceDocumentSubject> Subjects);
