using System;
using System.Text.Json;
using FastEndpoints;

namespace Fdw.Documents.Records.Endpoints;

/// <summary>Lists an organization's requirements, in one status or all.</summary>
public class ListRequirementsRequest : DocumentRecordsRequest
{
    /// <summary>Gets or sets the status, or null for every status.</summary>
    [QueryParam]
    public string? Status { get; set; }
}
