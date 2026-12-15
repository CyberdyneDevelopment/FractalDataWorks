using System;
using Fdw.Documents.Abstractions;
using Fdw.Documents.Records.Abstractions;

namespace Fdw.Services.Workspaces;

/// <summary>The record of a workspace document's file as the workspace document service writes it to the document record layer (FDW-8981).</summary>
/// <param name="Id">The file's public id, a UUIDv7 the service set.</param>
/// <param name="DocumentId">The document the file belongs to.</param>
/// <param name="FileType">The file type, as the workspace document settings state it.</param>
/// <param name="Length">The size in bytes, as the store reported it.</param>
/// <param name="ContentHash">The hash of the content, which the service computed while the bytes were stored.</param>
/// <param name="Purpose">What the store is for.</param>
/// <param name="Path">The file's path, relative to the root of the store.</param>
/// <param name="StoredUnder">The assignment the store was resolved through.</param>
internal sealed record WorkspaceStoredMedia(
    Guid Id,
    Guid DocumentId,
    string FileType,
    long Length,
    string ContentHash,
    string Purpose,
    DocumentPath Path,
    Guid StoredUnder) : IStoredMedia;
