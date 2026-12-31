using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Results;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>Disables a pipeline, for a policy (FDW-9493) (FDW-3936); a person enables it again.</summary>
public interface IPipelineDisabler
{
    /// <summary>Disables a pipeline and records why.</summary>
    /// <param name="firing">The rule that fired; its subject names the pipeline and its reason is recorded.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Success, or a failure naming why the pipeline could not be disabled.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result> Disable(PolicyFiring<IEvaluationSubject> firing, CancellationToken cancellationToken = default);
}
