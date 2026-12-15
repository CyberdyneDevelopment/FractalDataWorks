using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Services.Quality.Abstractions.TypeCollections.QualityCheckOutcomeOptions;

namespace Fdw.Services.Quality.Evaluations;

/// <summary>What a quality check found in a data set (FDW-9497): how it ended, the rows it passed, failed and did not judge, and what it measured.</summary>
/// <param name="Outcome">How the check ended.</param>
/// <param name="PassCount">The rows that met the check.</param>
/// <param name="FailCount">The rows that did not.</param>
/// <param name="SkipCount">The rows the check did not judge.</param>
/// <param name="Measurement">What the check measured, which the evaluation's rules read.</param>
public sealed record QualityVerdict(IQualityCheckOutcome Outcome, int PassCount, int FailCount, int SkipCount, Measurement Measurement);
