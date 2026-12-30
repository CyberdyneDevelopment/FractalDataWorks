using System;
using Fdw.Documents.Records.Abstractions;

namespace Fdw.Services.Workspaces;

/// <summary>The record of a workspace document as the workspace document service writes it to the document record layer (FDW-8981).</summary>
/// <param name="Id">The document's public id, a UUIDv7 the service set.</param>
/// <param name="OrganizationId">The organization the document belongs to.</param>
/// <param name="DocumentType">The document type code.</param>
/// <param name="Title">The title.</param>
/// <param name="State">The workflow stage code.</param>
/// <param name="EffectiveDate">The date it takes effect; none for a workspace document.</param>
/// <param name="UploadedAt">When it was uploaded.</param>
/// <param name="RecordId">The record node it is attached to; none for a workspace document.</param>
internal sealed record WorkspaceDocumentRecord(
    Guid Id,
    Guid OrganizationId,
    string DocumentType,
    string Title,
    string State,
    DateTimeOffset? EffectiveDate,
    DateTimeOffset UploadedAt,
    Guid? RecordId) : IDocumentRecord;
