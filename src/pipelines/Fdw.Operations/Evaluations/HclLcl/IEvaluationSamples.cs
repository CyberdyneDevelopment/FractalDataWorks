using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Operations.Evaluations.HclLcl;

/// <summary>The samples HCL-LCL evaluations keep of the facts they measure (FDW-9501), in ops.EvaluationSample on the operational store.</summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IEvaluationSamples
{
    /// <summary>The newest values of a series, newest first.</summary>
    /// <param name="series">The series.</param>
    /// <param name="take">How many to read.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The values; a failure when the store is not stated or is not read.</returns>
    Task<Result<IReadOnlyList<double>>> Newest(EvaluationSampleSeries series, int take, CancellationToken cancellationToken = default);

    /// <summary>Keeps a sample.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success; a failure when it is not kept.</returns>
    Task<Result> Keep(EvaluationSample sample, CancellationToken cancellationToken = default);

    /// <summary>Removes the samples of a series past the newest <paramref name="keep"/>.</summary>
    /// <param name="series">The series.</param>
    /// <param name="keep">How many of the newest are kept.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success; a failure when they are not removed.</returns>
    Task<Result> Trim(EvaluationSampleSeries series, int keep, CancellationToken cancellationToken = default);
}
