using System;
using System.Collections.Generic;
using Fdw.Operations.Abstractions.Evaluations;

namespace Fdw.Operations.Abstractions.Policies;

/// <summary>A component of a pipeline run, when it ends. The subject of the <c>ComponentRun</c> option of <see cref="EvaluationSubjects"/> (FDW-9499), with its facts typed.</summary>
/// <param name="SubjectId">The subject's Id in its domain table; evaluations are attached by it.</param>
/// <param name="Name">The subject's name; a component is "pipeline/component".</param>
/// <param name="TenantId">The tenant the subject belongs to.</param>
/// <param name="RunId">The run the facts were measured in.</param>
/// <param name="At">When the facts were measured.</param>
/// <param name="RowsIn">The rows that came in on the component's inputs.</param>
/// <param name="RowsOut">The rows that left on the component's outputs, not counting its error outputs.</param>
/// <param name="Rejected">The rows that left through the component's error outputs.</param>
/// <param name="RunTime">How long the component ran, from its start to its end; absent when the executor did not say.</param>
/// <param name="ResultCode">The code of the failure the component ended with; absent when it succeeded, was cancelled, or its failure carries no code.</param>
public sealed record ComponentRun(
    Guid SubjectId,
    string Name,
    Guid TenantId,
    Guid? RunId,
    DateTimeOffset At,
    long RowsIn,
    long RowsOut,
    long Rejected,
    TimeSpan? RunTime,
    string? ResultCode) : IEvaluationSubject
{
    /// <inheritdoc/>
    public IEvaluationSubjectKind Kind => EvaluationSubjectKinds.ByName("Component");

    /// <inheritdoc/>
    public IEvaluationSubjectType SubjectType => EvaluationSubjects.ByName("ComponentRun");

    /// <inheritdoc/>
    public IReadOnlyDictionary<string, object?> Facts => new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["rowsIn"] = RowsIn,
            ["rowsOut"] = RowsOut,
            ["rejected"] = Rejected,
            ["runTime"] = RunTime,
            ["resultCode"] = ResultCode,
        };
}
