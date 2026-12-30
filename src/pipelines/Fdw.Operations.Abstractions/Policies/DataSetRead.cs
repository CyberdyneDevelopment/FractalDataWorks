using System;
using System.Collections.Generic;
using Fdw.Operations.Abstractions.Evaluations;

namespace Fdw.Operations.Abstractions.Policies;

/// <summary>A read of a data set. The subject of the <c>DataSetRead</c> option of <see cref="EvaluationSubjects"/> (FDW-9499), with its facts typed.</summary>
/// <param name="SubjectId">The subject's Id in its domain table; evaluations are attached by it.</param>
/// <param name="Name">The subject's name.</param>
/// <param name="TenantId">The tenant the subject belongs to.</param>
/// <param name="At">When the facts were measured.</param>
/// <param name="RowCount">How many rows the read returned.</param>
/// <param name="Rows">The rows the read returned, by column name, for an evaluation that judges the rows themselves.</param>
public sealed record DataSetRead(
    Guid SubjectId,
    string Name,
    Guid TenantId,
    DateTimeOffset At,
    long RowCount,
    IReadOnlyList<IReadOnlyDictionary<string, object?>> Rows) : IEvaluationSubject
{
    /// <inheritdoc/>
    public IEvaluationSubjectKind Kind => EvaluationSubjectKinds.ByName("DataSet");

    /// <inheritdoc/>
    public Guid? RunId => null;

    /// <inheritdoc/>
    public IEvaluationSubjectType SubjectType => EvaluationSubjects.ByName("DataSetRead");

    /// <inheritdoc/>
    public IReadOnlyDictionary<string, object?> Facts => new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["rowCount"] = RowCount,
        };
}
