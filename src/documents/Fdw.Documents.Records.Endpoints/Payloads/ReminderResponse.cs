using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Documents.Records.Abstractions;

namespace Fdw.Documents.Records.Endpoints;

/// <summary>A reminder that was sent.</summary>
public sealed class ReminderResponse
{
    /// <summary>Gets or sets the entry's id.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the requirement it was about, when one.</summary>
    public Guid? RequirementId { get; set; }

    /// <summary>Gets or sets the document it was about, when one.</summary>
    public Guid? DocumentId { get; set; }

    /// <summary>Gets or sets the reminder rule it came from.</summary>
    public Guid? RuleId { get; set; }

    /// <summary>Gets or sets the rule's name when it was sent.</summary>
    public string RuleName { get; set; } = string.Empty;

    /// <summary>Gets or sets the level: a first notice or an escalation.</summary>
    public string Level { get; set; } = string.Empty;

    /// <summary>Gets or sets the channel.</summary>
    public string Channel { get; set; } = string.Empty;

    /// <summary>Gets or sets everyone it went to.</summary>
    public IReadOnlyList<string> Recipients { get; set; } = [];

    /// <summary>Gets or sets when it was sent.</summary>
    public DateTimeOffset SentAt { get; set; }

    /// <summary>Gets or sets a value indicating whether it was delivered.</summary>
    public bool Delivered { get; set; }

    /// <summary>Gets or sets the note, such as why it was not delivered.</summary>
    public string? Note { get; set; }

    internal static ReminderResponse From(IReminderEntry e) => new()
    {
        Id = e.Id, RequirementId = e.RequirementId, DocumentId = e.DocumentId, RuleId = e.RuleId, RuleName = e.RuleName, Level = e.Level,
        Channel = e.Channel, Recipients = e.Recipients, SentAt = e.SentAt, Delivered = e.Delivered, Note = e.Note,
    };
}
