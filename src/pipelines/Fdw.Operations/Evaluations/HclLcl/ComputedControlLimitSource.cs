using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Evaluations.HclLcl;

/// <summary>
/// Limits computed from the evaluation's own history: the mean of the newest SampleCount samples of the fact on the subject, plus and minus SigmaMultiplier standard
/// deviations. It judges once MinimumSamples are kept, and the samples are read before the value being judged is kept, so a value is never inside its own limits.
/// </summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ControlLimitSources), "Computed")]
public sealed class ComputedControlLimitSource : ControlLimitSourceBase
{
    /// <summary>Initializes a new instance of the <see cref="ComputedControlLimitSource"/> class.</summary>
    public ComputedControlLimitSource()
        : base("Computed", "Limits computed from the newest samples of the fact: their mean plus and minus SigmaMultiplier standard deviations.", readsSamples: true)
    {
    }

    /// <inheritdoc/>
    public override IReadOnlyList<string> Faults(HclLclEvaluationConfiguration configuration, int keptSamples)
    {
        var faults = new List<string>();
        if (configuration.SigmaMultiplier is not > 0)
        {
            faults.Add("a Computed source states a SigmaMultiplier above zero");
        }

        if (configuration.SampleCount is not >= 2)
        {
            faults.Add("a Computed source states a SampleCount of at least 2");
        }
        else if (configuration.SampleCount > keptSamples)
        {
            faults.Add($"SampleCount {configuration.SampleCount} is above the {keptSamples} samples kept of a fact on a subject");
        }

        if (configuration.MinimumSamples is not >= 2 || configuration.MinimumSamples > configuration.SampleCount)
        {
            faults.Add("a Computed source states MinimumSamples of at least 2 and no more than SampleCount");
        }

        if (configuration.HighLimit is not null || configuration.LowLimit is not null)
        {
            faults.Add("a Computed source states no HighLimit or LowLimit");
        }

        return faults;
    }

    /// <inheritdoc/>
    /// <remarks>Read with !: Faults refuses a Computed source that does not state it, on save and again when the factory builds the evaluator.</remarks>
    public override int SamplesRead(HclLclEvaluationConfiguration configuration) => configuration.SampleCount!.Value;

    /// <inheritdoc/>
    public override int SamplesNeeded(HclLclEvaluationConfiguration configuration) => configuration.MinimumSamples!.Value;

    /// <inheritdoc/>
    public override ControlLimits Limits(HclLclEvaluationConfiguration configuration, IReadOnlyList<double> samples)
    {
        var mean = samples.Average();
        var sigma = Math.Sqrt(samples.Sum(sample => (sample - mean) * (sample - mean)) / (samples.Count - 1));
        var spread = configuration.SigmaMultiplier!.Value * sigma;
        return new ControlLimits(mean + spread, mean - spread, mean, sigma);
    }
}
