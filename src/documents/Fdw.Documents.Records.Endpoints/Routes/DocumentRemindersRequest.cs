using System;
using System.Text.Json;
using FastEndpoints;

namespace Fdw.Documents.Records.Endpoints;

/// <summary>Lists the reminders sent about a document.</summary>
public class DocumentRemindersRequest : DocumentRecordsRequest
{
    /// <summary>Gets or sets the document's public id.</summary>
    public Guid DocumentId { get; set; }
}
