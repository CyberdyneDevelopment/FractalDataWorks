using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Evaluations;
using Fdw.Results;
using Fdw.Services.Quality.Abstractions.TypeCollections.QualityCheckOutcomeOptions;
using Fdw.Services.Quality.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Quality.Evaluations;

/// <summary>
/// Base of the evaluators of the Quality types (FDW-9497). A check of a data set read states how it ended, and the values it measured are what the evaluation's rules
/// read. A check that cannot judge the rows answers not judged with its reason; it is never read as a pass.
/// </summary>
/// <typeparam name="TConfiguration">The type's configuration.</typeparam>
public abstract class QualityEvaluatorBase<TConfiguration> : EvaluatorBase<DataSetRead, TConfiguration>, IQualityEvaluator
    where TConfiguration : IQualityEvaluationConfiguration
{
    /// <summary>Initializes a new instance of the <see cref="QualityEvaluatorBase{TConfiguration}"/> class.</summary>
    /// <param name="configuration">The evaluation's configuration.</param>
    /// <param name="logger">The logger.</param>
    protected QualityEvaluatorBase(TConfiguration configuration, ILogger<QualityEvaluatorBase<TConfiguration>> logger)
        : base(configuration, logger)
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override Task<Result<Measurement>> Measure(DataSetRead subject, CancellationToken cancellationToken = default)
        => Task.FromResult(Result<Measurement>.Succeeded(Check(subject).Measurement));

    /// <inheritdoc/>
    public QualityVerdict Check(DataSetRead subject)
    {
        var verdict = Judge(subject);
        QualityEvaluationLog<EvaluatorBase<DataSetRead, TConfiguration>>.Checked(Logger, Configuration.Name, verdict.Outcome.Name, verdict.PassCount, verdict.FailCount, verdict.SkipCount);
        return verdict;
    }

    /// <summary>Judges a read of a data set.</summary>
    /// <param name="subject">The read.</param>
    /// <returns>What the check found.</returns>
    protected abstract QualityVerdict Judge(DataSetRead subject);

    /// <summary>The verdict of a check of each row: it passes when no row breaks it.</summary>
    /// <param name="subject">The read.</param>
    /// <param name="violations">The rows that break the check.</param>
    /// <returns>The verdict, measuring the rows read and the rows that break it.</returns>
    protected static QualityVerdict OfRows(DataSetRead subject, int violations) => new(
        QualityCheckOutcomes.ByName(violations == 0 ? "Passed" : "Failed"),
        subject.Rows.Count - violations,
        violations,
        0,
        Measurement.Of(Measured(subject, (QualityFacts.Violations, (long)violations))));

    /// <summary>
    /// The verdict of a check of the whole data set, such as its row count: every row passes when it holds and every row fails when it does not, since no one row
    /// breaks it.
    /// </summary>
    /// <param name="subject">The read.</param>
    /// <param name="holds">Whether the data set meets the check.</param>
    /// <param name="measured">What the check measured, besides the rows read.</param>
    /// <returns>The verdict.</returns>
    protected static QualityVerdict OfWhole(DataSetRead subject, bool holds, params (string Fact, object Value)[] measured) => new(
        QualityCheckOutcomes.ByName(holds ? "Passed" : "Failed"),
        holds ? subject.Rows.Count : 0,
        holds ? 0 : subject.Rows.Count,
        0,
        Measurement.Of(Measured(subject, measured)));

    /// <summary>The verdict of a check that could not judge the rows: every row is not judged.</summary>
    /// <param name="subject">The read.</param>
    /// <param name="reason">Why the rows were not judged.</param>
    /// <param name="detail">The detail of the reason.</param>
    /// <returns>The verdict.</returns>
    protected static QualityVerdict NotJudged(DataSetRead subject, INotJudgedReason reason, string detail) => new(
        QualityCheckOutcomes.ByName("NotJudged"), 0, 0, subject.Rows.Count, Measurement.NotJudgedFor(reason, detail));

    private static Dictionary<string, object?> Measured(DataSetRead subject, params (string Fact, object Value)[] measured)
    {
        var values = new Dictionary<string, object?>(StringComparer.Ordinal) { [QualityFacts.RowCount] = subject.RowCount };
        foreach (var (fact, value) in measured)
        {
            values[fact] = value;
        }

        return values;
    }
}
