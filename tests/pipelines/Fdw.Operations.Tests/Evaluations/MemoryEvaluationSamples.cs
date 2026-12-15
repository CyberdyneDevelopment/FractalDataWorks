using System.Collections.Generic;
using Fdw.Operations.Evaluations.HclLcl;
using Fdw.Results;

namespace Fdw.Operations.Tests.Evaluations;

/// <summary>The samples of HCL-LCL evaluations held in memory (FDW-9501): newest first by the moment measured, kept to their series, trimmed past a number.</summary>
internal sealed class MemoryEvaluationSamples : IEvaluationSamples
{
    private readonly List<EvaluationSample> _kept = [];

    /// <summary>Gets the samples kept.</summary>
    public IReadOnlyList<EvaluationSample> Kept => _kept;

    /// <inheritdoc/>
    public Task<IGenericResult<IReadOnlyList<double>>> Newest(EvaluationSampleSeries series, int take, CancellationToken cancellationToken = default)
        => Task.FromResult(GenericResult<IReadOnlyList<double>>.Success([.. Of(series).Take(take).Select(sample => sample.Value)]));

    /// <inheritdoc/>
    public Task<IGenericResult> Keep(EvaluationSample sample, CancellationToken cancellationToken = default)
    {
        _kept.Add(sample);
        return Task.FromResult(GenericResult.Success());
    }

    /// <inheritdoc/>
    public Task<IGenericResult> Trim(EvaluationSampleSeries series, int keep, CancellationToken cancellationToken = default)
    {
        foreach (var past in Of(series).Skip(keep).ToList())
        {
            _kept.Remove(past);
        }

        return Task.FromResult(GenericResult.Success());
    }

    private IEnumerable<EvaluationSample> Of(EvaluationSampleSeries series) => _kept.Where(sample => sample.Series == series).OrderByDescending(sample => sample.MeasuredAt);
}
