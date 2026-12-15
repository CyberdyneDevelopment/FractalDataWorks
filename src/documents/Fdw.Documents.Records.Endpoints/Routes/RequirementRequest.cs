using System;
using System.Text.Json;
using FastEndpoints;

namespace Fdw.Documents.Records.Endpoints;

/// <summary>A call about one requirement.</summary>
public class RequirementRequest : DocumentRecordsRequest
{
    /// <summary>Gets or sets the requirement's public id.</summary>
    public Guid RequirementId { get; set; }
}
