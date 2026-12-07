using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Documents.Records.Abstractions;

namespace Fdw.Documents.Records.Endpoints;

/// <summary>A step taken on a requirement.</summary>
public sealed class RequirementEventResponse
{
    /// <summary>Gets or sets the step's id.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the requirement.</summary>
    public Guid RequirementId { get; set; }

    /// <summary>Gets or sets what the step did.</summary>
    public string Outcome { get; set; } = string.Empty;

    /// <summary>Gets or sets when.</summary>
    public DateTimeOffset At { get; set; }

    /// <summary>Gets or sets who, by name as recorded.</summary>
    public string By { get; set; } = string.Empty;

    /// <summary>Gets or sets who, by user id, when known.</summary>
    public Guid? ByUserId { get; set; }

    /// <summary>Gets or sets the comment.</summary>
    public string? Comment { get; set; }

    internal static RequirementEventResponse From(IRequirementEvent e) => new()
    {
        Id = e.Id, RequirementId = e.RequirementId, Outcome = e.Outcome, At = e.At, By = e.By, ByUserId = e.ByUserId, Comment = e.Comment,
    };
}
