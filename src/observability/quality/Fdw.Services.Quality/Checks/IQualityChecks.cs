using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Results;
using Fdw.Services.Buffering;
using Fdw.Services.Quality.Evaluations;

namespace Fdw.Services.Quality.Checks;

/// <summary>
/// The checks of data sets (FDW-9497, FDW-9867): the evaluations of the Quality types on the data sets they are attached to. The evaluations themselves are created,
/// read, changed and attached as any evaluation is; this finds what each is on, checks a read of a data set against them and fires what their rules state.
/// </summary>
[MustStayInline("Quality verdicts: the caller reads the verdict of each check and what its rules fired.")]
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IQualityChecks
{
    /// <summary>Reads the checks on one data set, those turned off too.</summary>
    /// <param name="dataSetId">The data set.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The checks; a refusal when no data set has the id.</returns>
    Task<Result<IReadOnlyList<QualityCheckTarget>>> OnDataSet(Guid dataSetId, CancellationToken cancellationToken = default);

    /// <summary>Reads one evaluation on each data set it is attached to.</summary>
    /// <param name="evaluationId">The evaluation.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The checks; a refusal when no evaluation has the id, its type does not check a data set, or it is on no data set.</returns>
    Task<Result<IReadOnlyList<QualityCheckTarget>>> OfEvaluation(Guid evaluationId, CancellationToken cancellationToken = default);

    /// <summary>Reads every check there is: each evaluation of a Quality type on each data set it is attached to. One on no data set is none.</summary>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The checks.</returns>
    Task<Result<IReadOnlyList<QualityCheckTarget>>> Every(CancellationToken cancellationToken = default);

    /// <summary>Checks one read of a data set against checks of it.</summary>
    /// <param name="subject">The read: the data set's rows, for the caller's tenant.</param>
    /// <param name="targets">The checks.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>What each found, in the given order.</returns>
    Task<Result<IReadOnlyList<QualityCheck>>> Check(DataSetRead subject, IReadOnlyList<QualityCheckTarget> targets, CancellationToken cancellationToken = default);

    /// <summary>Judges the rules the checked evaluations state against what their checks measured, and fires their policies.</summary>
    /// <param name="subject">The read the checks were of.</param>
    /// <param name="checks">The checks.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>What fired.</returns>
    Task<Result<EvaluationReport>> Fire(DataSetRead subject, IReadOnlyList<QualityCheck> checks, CancellationToken cancellationToken = default);
}
