using System;

namespace Fdw.Operations.Evaluations;

/// <summary>What an entry of a rule that fires on entry is kept by (FDW-9499): one rule of one evaluation, on one occurrence of one subject of one tenant.</summary>
/// <param name="TenantId">The tenant of the subject.</param>
/// <param name="EvaluationId">The durable Id of the evaluation.</param>
/// <param name="EvaluationName">The evaluation's name, for the log.</param>
/// <param name="RuleOrdinal">The rule, counted from 1.</param>
/// <param name="SubjectKind">The kind the subject is attached at.</param>
/// <param name="SubjectId">The Id of the subject.</param>
/// <param name="OccurrenceKey">Which occurrence of the subject; empty for a subject judged as one.</param>
internal sealed record EvaluationEntryKey(Guid TenantId, Guid EvaluationId, string EvaluationName, int RuleOrdinal, string SubjectKind, Guid SubjectId, string OccurrenceKey)
{
    /// <summary>Says whether a row is this entry.</summary>
    /// <param name="row">The row.</param>
    /// <returns>Whether the row is kept by this key.</returns>
    public bool Is(EvaluationEntryRow row)
        => row.TenantId == TenantId && row.EvaluationId == EvaluationId && row.RuleOrdinal == RuleOrdinal && row.SubjectId == SubjectId
            && string.Equals(row.SubjectKind, SubjectKind, StringComparison.Ordinal) && string.Equals(row.OccurrenceKey, OccurrenceKey, StringComparison.Ordinal);
}
