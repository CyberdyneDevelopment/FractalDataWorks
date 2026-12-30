using System;
using System.Text.Json;
using FastEndpoints;

namespace Fdw.Documents.Records.Endpoints;

/// <summary>A call about one organization's document records.</summary>
public class DocumentRecordsRequest
{
    /// <summary>Gets or sets the organization.</summary>
    public Guid OrganizationId { get; set; }
}
