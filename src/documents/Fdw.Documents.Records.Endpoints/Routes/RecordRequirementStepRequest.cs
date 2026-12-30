using System;
using System.Text.Json;
using FastEndpoints;

namespace Fdw.Documents.Records.Endpoints;

/// <summary>Records a step taken on a requirement by the caller.</summary>
public class RecordRequirementStepRequest : RequirementRequest
{
    /// <summary>Gets or sets what the step did, such as Approved, Denied, Commented or Held.</summary>
    public string Outcome { get; set; } = string.Empty;

    /// <summary>Gets or sets the comment.</summary>
    public string? Comment { get; set; }
}
