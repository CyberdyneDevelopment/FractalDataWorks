using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Evaluations.HclLcl;

/// <summary>
/// Builds the evaluators of HCL-LCL evaluations (FDW-9501). The limit source is found once, here: a stored row whose source is no option, or whose members do not fit it,
/// is refused, never given a stand-in.
/// </summary>
public sealed class HclLclEvaluatorFactory : EvaluatorFactoryBase<HclLclEvaluator, HclLclEvaluationConfiguration>
{
    private readonly IEvaluationSamples _samples;
    private readonly HclLclSettings _settings;

    /// <summary>Initializes a new instance of the <see cref="HclLclEvaluatorFactory"/> class.</summary>
    /// <param name="samples">The samples the evaluators read and keep.</param>
    /// <param name="settings">The HCL-LCL settings the host states.</param>
    /// <param name="logger">The logger the factory and its evaluators write to.</param>
    public HclLclEvaluatorFactory(IEvaluationSamples samples, HclLclSettings settings, ILogger<HclLclEvaluatorFactory> logger)
        : base(logger)
    {
        _samples = samples;
        _settings = settings;
    }

    /// <inheritdoc/>
    public override IGenericResult<HclLclEvaluator> Create(HclLclEvaluationConfiguration configuration)
    {
        var limits = HclLclChecks.Limits(configuration, _settings.SamplesKeptPerSubject, Logger);
        return limits.IsFailure ? limits.ToNewResult<HclLclEvaluator>() : base.Create(configuration);
    }

    /// <inheritdoc/>
    protected override HclLclEvaluator Build(HclLclEvaluationConfiguration configuration)
        => new(configuration, ControlLimitSources.ByName(configuration.LimitSource), _samples, _settings, Logger);
}
