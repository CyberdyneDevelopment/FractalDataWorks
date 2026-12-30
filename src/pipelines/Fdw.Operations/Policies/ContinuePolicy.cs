using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Policies;

using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Policies;

/// <summary>A Continue policy (FDW-9493). Goes on and does nothing else; the rule is reported as matched.</summary>
public sealed class ContinuePolicy : PolicyBase<ContinuePolicyConfiguration>
{


    /// <summary>Initializes a new instance of the <see cref="ContinuePolicy"/> class.</summary>
    /// <param name="configuration">The policy's configuration.</param>
    /// <param name="logger">The logger a failure of the policy writes to.</param>
    public ContinuePolicy(ContinuePolicyConfiguration configuration, ILogger logger)
        : base(configuration, logger)
    {

    }

    /// <inheritdoc/>
    [ReturnsResultCodes]
    public override Task<Result> Act(PolicyFiring<IEvaluationSubject> firing, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(Result.Succeeded());
    }
}
