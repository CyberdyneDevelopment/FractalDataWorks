using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Data;

namespace Fdw.Operations.Evaluations;

/// <summary>
/// One row of ops.EvaluationEntry (FDW-9499): a rule of an evaluation that fires on entry, whose criteria started to hold on a subject. It is open until they stop holding, and
/// while it is open the rule does not fire again, on this host or any other, before or after a restart. Property names match the column names exactly.
/// </summary>
[ExcludeFromCodeCoverage]
[GenerateMapper]
public sealed class EvaluationEntryRow
{
    /// <summary>Gets or sets the entry's Id.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the tenant of the subject.</summary>
    public Guid TenantId { get; set; }

    /// <summary>Gets or sets the durable Id of the evaluation.</summary>
    public Guid EvaluationId { get; set; }

    /// <summary>Gets or sets the rule, counted from 1 in the order the rules are stated.</summary>
    public int RuleOrdinal { get; set; }

    /// <summary>Gets or sets the kind the subject is attached at, an <c>EvaluationSubjectKinds</c> option.</summary>
    public string SubjectKind { get; set; } = string.Empty;

    /// <summary>Gets or sets the Id of the subject.</summary>
    public Guid SubjectId { get; set; }

    /// <summary>Gets or sets which occurrence of the subject the entry is about; empty for a subject judged as one (a key of its own is FDW-9502's, for a window or a fire).</summary>
    public string OccurrenceKey { get; set; } = string.Empty;

    /// <summary>Gets or sets when the criteria started to hold.</summary>
    public DateTimeOffset EnteredAt { get; set; }

    /// <summary>Gets or sets when they stopped holding; none while the entry is open.</summary>
    public DateTimeOffset? LeftAt { get; set; }
}
