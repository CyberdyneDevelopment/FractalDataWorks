using System.Collections.Generic;
using Fdw.Collections;

namespace Fdw.Operations.Evaluations.HclLcl;

/// <summary>Base class for the options of <see cref="ControlLimitSources"/> (FDW-9501), using the CRTP pattern.</summary>
public abstract class ControlLimitSourceBase : TypeOptionBase<ControlLimitSourceBase>, IControlLimitSource
{
    /// <summary>Initializes a new instance of the <see cref="ControlLimitSourceBase"/> class.</summary>
    /// <param name="name">The option name, as the evaluation's configuration states it.</param>
    /// <param name="description">The source, as the console shows it.</param>
    /// <param name="readsSamples">Whether the source reads the samples kept of the fact.</param>
    protected ControlLimitSourceBase(string name, string description, bool readsSamples)
        : base(name, name, description, "ControlLimitSources")
    {
        ReadsSamples = readsSamples;
    }

    /// <inheritdoc/>
    public bool ReadsSamples { get; }

    /// <inheritdoc/>
    public abstract IReadOnlyList<string> Faults(HclLclEvaluationConfiguration configuration, int keptSamples);

    /// <inheritdoc/>
    public abstract int SamplesRead(HclLclEvaluationConfiguration configuration);

    /// <inheritdoc/>
    public abstract int SamplesNeeded(HclLclEvaluationConfiguration configuration);

    /// <inheritdoc/>
    public abstract ControlLimits Limits(HclLclEvaluationConfiguration configuration, IReadOnlyList<double> samples);
}
