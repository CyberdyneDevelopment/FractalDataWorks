using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Documents.Records.Abstractions;

namespace Fdw.Documents.Records.Endpoints;

/// <summary>A document of an organization: what it is and where it stands.</summary>
public sealed class DocumentRecordResponse
{
    /// <summary>Gets or sets the document's public id.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the organization it belongs to.</summary>
    public Guid OrganizationId { get; set; }

    /// <summary>Gets or sets the document type.</summary>
    public string DocumentType { get; set; } = string.Empty;

    /// <summary>Gets or sets the title.</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>Gets or sets the workflow stage it is in.</summary>
    public string State { get; set; } = string.Empty;

    /// <summary>Gets or sets the date it takes effect, when it has one.</summary>
    public DateTimeOffset? EffectiveDate { get; set; }

    /// <summary>Gets or sets when it was uploaded.</summary>
    public DateTimeOffset UploadedAt { get; set; }

    /// <summary>Gets or sets the record node it is attached to, when it is attached to one.</summary>
    public Guid? RecordId { get; set; }

    internal static DocumentRecordResponse From(IDocumentRecord d) => new()
    {
        Id = d.Id, OrganizationId = d.OrganizationId, DocumentType = d.DocumentType, Title = d.Title, State = d.State,
        EffectiveDate = d.EffectiveDate, UploadedAt = d.UploadedAt, RecordId = d.RecordId,
    };
}
