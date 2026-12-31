using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Policies;

/// <summary>A DisablePipeline policy (FDW-9493). Disables the pipeline until a person enables it again; a run in flight finishes.</summary>
public sealed class DisablePipelinePolicy : PolicyBase<DisablePipelinePolicyConfiguration>
{
    private readonly IPipelineDisabler? _disabler;

    /// <summary>Initializes a new instance of the <see cref="DisablePipelinePolicy"/> class.</summary>
    /// <param name="configuration">The policy's configuration.</param>
    /// <param name="disabler">What the policy acts through; null when the host registered none, and the policy then refuses.</param>
    /// <param name="logger">The logger a failure of the policy writes to.</param>
    public DisablePipelinePolicy(DisablePipelinePolicyConfiguration configuration, IPipelineDisabler? disabler, ILogger logger)
        : base(configuration, logger)
    {
        _disabler = disabler;
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result> Act(PolicyFiring<IEvaluationSubject> firing, CancellationToken cancellationToken = default)
    {
        return _disabler is null
            ? ServiceMissing(firing, nameof(IPipelineDisabler))
            : await _disabler.Disable(firing, cancellationToken).ConfigureAwait(false);
    }
}
