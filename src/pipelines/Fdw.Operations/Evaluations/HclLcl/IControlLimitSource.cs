using System.Collections.Generic;
using Fdw.Collections;

namespace Fdw.Operations.Evaluations.HclLcl;

/// <summary>Where an HCL-LCL evaluation's control limits come from (FDW-9501): which members it states, how many samples it reads and how it finds the limits.</summary>
public interface IControlLimitSource : ITypeOption<int, IControlLimitSource>
{
    /// <summary>Gets a value indicating whether the source reads the samples kept of the fact before the new one is kept.</summary>
    bool ReadsSamples { get; }

    /// <summary>What is wrong with an evaluation's members for this source: each a sentence, none when they fit.</summary>
    /// <param name="configuration">The evaluation's configuration.</param>
    /// <param name="keptSamples">How many samples a host keeps of a fact on a subject.</param>
    /// <returns>The faults, empty when there is none.</returns>
    IReadOnlyList<string> Faults(HclLclEvaluationConfiguration configuration, int keptSamples);

    /// <summary>How many of the newest samples the source reads.</summary>
    /// <param name="configuration">The evaluation's configuration, which <see cref="Faults"/> finds without fault.</param>
    /// <returns>The number; zero for a source that reads none.</returns>
    int SamplesRead(HclLclEvaluationConfiguration configuration);

    /// <summary>How many samples the source needs before it judges.</summary>
    /// <param name="configuration">The evaluation's configuration, which <see cref="Faults"/> finds without fault.</param>
    /// <returns>The number; zero for a source that reads none.</returns>
    int SamplesNeeded(HclLclEvaluationConfiguration configuration);

    /// <summary>The control limits.</summary>
    /// <param name="configuration">The evaluation's configuration, which <see cref="Faults"/> finds without fault.</param>
    /// <param name="samples">The samples read, newest first, never holding the value being judged.</param>
    /// <returns>The limits.</returns>
    ControlLimits Limits(HclLclEvaluationConfiguration configuration, IReadOnlyList<double> samples);
}
