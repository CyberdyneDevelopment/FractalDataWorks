using System;
using System.Collections.Generic;

namespace Fdw.Documents.Records.Abstractions;

/// <summary>
/// One entry of the reminder log (FDW-3395): a reminder sent about a requirement that is not yet satisfied, or about a document that has not
/// reached a stage in the days its reminder rule allows.
/// </summary>
public interface IReminderEntry
{
    /// <summary>Gets the entry's public id: a UUIDv7 the application set, never generated for it.</summary>
    Guid Id { get; }

    /// <summary>Gets the public id of the requirement the reminder was about, or null for a reminder about a document.</summary>
    Guid? RequirementId { get; }

    /// <summary>Gets the public id of the document the reminder was about, or null for a reminder about a requirement.</summary>
    Guid? DocumentId { get; }

    /// <summary>Gets the public id of the reminder rule (<see cref="Definitions.IReminderRuleDefinition"/>) that sent it, or null for one sent by hand.</summary>
    Guid? RuleId { get; }

    /// <summary>Gets the rule's name when the reminder was sent, so the log reads the same after the rule is renamed or removed.</summary>
    string RuleName { get; }

    /// <summary>Gets the level of the send: a first notice, or an escalation; a code the application defines.</summary>
    string Level { get; }

    /// <summary>Gets the channel it went by, a code the application defines (for example Email or Teams).</summary>
    string Channel { get; }

    /// <summary>Gets everyone it was sent to, as the channel addresses them.</summary>
    IReadOnlyList<string> Recipients { get; }

    /// <summary>Gets when the reminder was sent.</summary>
    DateTimeOffset SentAt { get; }

    /// <summary>Gets whether the channel took the reminder.</summary>
    bool Delivered { get; }

    /// <summary>Gets a note on the send, such as why the channel refused it, or null when there is none.</summary>
    string? Note { get; }
}
