using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Evaluations.HclLcl;

/// <summary>Limits the evaluation states: a HighLimit, a LowLimit or both, and none of the members that compute limits. It reads no samples.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ControlLimitSources), "Stated")]
public sealed class StatedControlLimitSource : ControlLimitSourceBase
{
    /// <summary>Initializes a new instance of the <see cref="StatedControlLimitSource"/> class.</summary>
    public StatedControlLimitSource()
        : base("Stated", "Limits the evaluation states: a HighLimit, a LowLimit or both.", readsSamples: false)
    {
    }

    /// <inheritdoc/>
    public override IReadOnlyList<string> Faults(HclLclEvaluationConfiguration configuration, int keptSamples)
    {
        var faults = new List<string>();
        if (configuration.HighLimit is null && configuration.LowLimit is null)
        {
            faults.Add("a Stated source states a HighLimit, a LowLimit or both");
        }
        else if (configuration.HighLimit <= configuration.LowLimit)
        {
            faults.Add("HighLimit is not above LowLimit");
        }

        if (configuration.SigmaMultiplier is not null || configuration.SampleCount is not null || configuration.MinimumSamples is not null)
        {
            faults.Add("a Stated source states no SigmaMultiplier, SampleCount or MinimumSamples");
        }

        return faults;
    }

    /// <inheritdoc/>
    public override int SamplesRead(HclLclEvaluationConfiguration configuration) => 0;

    /// <inheritdoc/>
    public override int SamplesNeeded(HclLclEvaluationConfiguration configuration) => 0;

    /// <inheritdoc/>
    public override ControlLimits Limits(HclLclEvaluationConfiguration configuration, IReadOnlyList<double> samples)
        => new(configuration.HighLimit, configuration.LowLimit, null, null);
}
