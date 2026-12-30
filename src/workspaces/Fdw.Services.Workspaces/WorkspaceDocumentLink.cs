using System;
using Fdw.Documents.Records.Abstractions.Links;

namespace Fdw.Services.Workspaces;

/// <summary>A link of a workspace document, to its workspace or to what it is about, as the workspace document service writes it to the document record layer (FDW-8981).</summary>
/// <param name="Id">The link's public id, a UUIDv7 the service set.</param>
/// <param name="OrganizationId">The organization the link belongs to.</param>
/// <param name="DocumentId">The document the link starts from.</param>
/// <param name="LinkKind">The link kind code.</param>
/// <param name="TargetKind">The kind of thing the link points at.</param>
/// <param name="TargetId">The durable id of the thing the link points at.</param>
internal sealed record WorkspaceDocumentLink(
    Guid Id,
    Guid OrganizationId,
    Guid DocumentId,
    string LinkKind,
    string TargetKind,
    Guid TargetId) : IDocumentLink;
