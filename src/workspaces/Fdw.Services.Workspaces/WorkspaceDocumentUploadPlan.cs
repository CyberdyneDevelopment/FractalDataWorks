using System;
using System.Collections.Generic;
using Fdw.Documents.Abstractions;
using Fdw.Documents.Records.Abstractions;
using Fdw.Services.Connections.Abstractions;

namespace Fdw.Services.Workspaces;

/// <summary>Everything an upload needs once it has found the organization's stores and read its revision (FDW-8981): the ids it sets and the links it will write.</summary>
/// <param name="Workspace">The workspace the document is added to.</param>
/// <param name="Upload">The file.</param>
/// <param name="TenantId">The workspace's tenant, whose definitions bear on the document.</param>
/// <param name="Records">The organization's document records.</param>
/// <param name="Files">The organization's file store.</param>
/// <param name="Revision">The organization's revision the upload read.</param>
/// <param name="Record">The record it will save.</param>
/// <param name="Path">Where in the store the file goes.</param>
/// <param name="Links">The links it will write: to the workspace, and to what the document is about when that is stated.</param>
/// <param name="Progress">What it has written so far.</param>
internal sealed record WorkspaceDocumentUploadPlan(
    IWorkspaceImplementationConfiguration Workspace,
    WorkspaceDocumentUpload Upload,
    Guid TenantId,
    IDocumentRecordStore Records,
    IDocumentStore Files,
    long Revision,
    WorkspaceDocumentRecord Record,
    DocumentPath Path,
    IReadOnlyList<WorkspaceDocumentLink> Links,
    UploadProgress Progress);
