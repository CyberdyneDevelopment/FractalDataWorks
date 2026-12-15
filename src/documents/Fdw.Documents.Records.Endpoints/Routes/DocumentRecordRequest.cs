using System;
using System.Text.Json;
using FastEndpoints;

namespace Fdw.Documents.Records.Endpoints;

/// <summary>A call about one document.</summary>
public class DocumentRecordRequest : DocumentRecordsRequest
{
    /// <summary>Gets or sets the document's public id.</summary>
    public Guid DocumentId { get; set; }
}
