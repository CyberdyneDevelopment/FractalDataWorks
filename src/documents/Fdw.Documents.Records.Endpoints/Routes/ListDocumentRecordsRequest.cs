using System;
using System.Text.Json;
using FastEndpoints;

namespace Fdw.Documents.Records.Endpoints;

/// <summary>Lists an organization's documents of one document type.</summary>
public class ListDocumentRecordsRequest : DocumentRecordsRequest
{
    /// <summary>Gets or sets the document type to list; a call without one is refused.</summary>
    [QueryParam]
    public string? DocumentType { get; set; }
}
