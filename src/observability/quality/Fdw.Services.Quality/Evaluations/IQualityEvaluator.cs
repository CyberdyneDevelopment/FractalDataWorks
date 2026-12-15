using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;

namespace Fdw.Services.Quality.Evaluations;

/// <summary>The evaluator of a Quality type (FDW-9497): it checks a read of a data set and states how the check ended.</summary>
public interface IQualityEvaluator : IEvaluator<DataSetRead>
{
    /// <summary>Checks a read of a data set.</summary>
    /// <param name="subject">The read.</param>
    /// <returns>What the check found.</returns>
    QualityVerdict Check(DataSetRead subject);
}
