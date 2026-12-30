using System.Collections.Generic;
using Fdw.Operations.Abstractions.Evaluations;

namespace Fdw.Services.Quality.Evaluations;

/// <summary>The facts the Quality types measure (FDW-9497), which an evaluation's rules read.</summary>
public static class QualityFacts
{
    /// <summary>The rows the check read.</summary>
    public const string RowCount = "rowCount";

    /// <summary>The rows that did not meet the check.</summary>
    public const string Violations = "violations";

    /// <summary>The distinct values a field holds.</summary>
    public const string DistinctCount = "distinctCount";

    /// <summary>The share of rows whose field is null, 0 to 100.</summary>
    public const string NullPercentage = "nullPercentage";

    /// <summary>The rows the check read, as a field.</summary>
    public static readonly EvaluationField RowCountField = new(RowCount, EvaluationValueKinds.ByName("Count"), "rows", "Rows the check read.");

    /// <summary>The fields of a check that counts the rows that break it.</summary>
    /// <param name="violation">What a row that breaks the check is.</param>
    /// <returns>The rows read and the rows that break it.</returns>
    public static IReadOnlyList<EvaluationField> RowsAndViolations(string violation) =>
        [RowCountField, new EvaluationField(Violations, EvaluationValueKinds.ByName("Count"), "rows", violation)];
}
