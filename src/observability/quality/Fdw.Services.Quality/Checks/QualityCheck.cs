using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Services.Quality.Evaluations;

namespace Fdw.Services.Quality.Checks;

/// <summary>What one check of a data set found.</summary>
/// <param name="Target">The evaluation and the data set it was checked on.</param>
/// <param name="Verdict">The verdict.</param>
/// <param name="DurationMs">How long the check took, in milliseconds.</param>
/// <param name="Evaluation">The evaluation with the rules it states, which the check's facts are judged against.</param>
public sealed record QualityCheck(QualityCheckTarget Target, QualityVerdict Verdict, long DurationMs, Evaluation<DataSetRead> Evaluation);
