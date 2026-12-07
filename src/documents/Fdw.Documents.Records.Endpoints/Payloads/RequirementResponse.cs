using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Documents.Records.Abstractions;

namespace Fdw.Documents.Records.Endpoints;

/// <summary>A requirement on a record.</summary>
public sealed class RequirementResponse
{
    /// <summary>Gets or sets the requirement's public id.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the record it is on.</summary>
    public Guid RecordId { get; set; }

    /// <summary>Gets or sets the document type it expects.</summary>
    public string ExpectedDocumentType { get; set; } = string.Empty;

    /// <summary>Gets or sets the document that satisfies it, when one does.</summary>
    public Guid? SatisfiedBy { get; set; }

    /// <summary>Gets or sets the requirement rule it came from.</summary>
    public Guid? RuleId { get; set; }

    /// <summary>Gets or sets its status.</summary>
    public string Status { get; set; } = string.Empty;

    /// <summary>Gets or sets when it is due.</summary>
    public DateTimeOffset? DueDate { get; set; }

    internal static RequirementResponse From(IRecordRequirement r) => new()
    {
        Id = r.Id, RecordId = r.RecordId, ExpectedDocumentType = r.ExpectedDocumentType, SatisfiedBy = r.SatisfiedBy,
        RuleId = r.RuleId, Status = r.Status, DueDate = r.DueDate,
    };
}
