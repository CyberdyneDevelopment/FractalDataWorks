using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;

namespace Fdw.Services.Pipelines.Abstractions;

/// <summary>
/// Resolves configured pipelines and routes each to the implementation provider that owns it.
/// </summary>
public interface IPipelineConfigurationProvider
    : IDomainConfigurationProvider<IPipelineImplementationConfiguration>
{
    /// <summary>Judges whether the caller may delete a pipeline, asked before what goes ahead of it is removed (FDW-11040).</summary>
    /// <param name="pipeline">The stored pipeline.</param>
    /// <param name="cancellationToken">Cancels the judgment.</param>
    /// <returns>Success, or why not.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result> MayDelete(IPipelineImplementationConfiguration pipeline, CancellationToken cancellationToken = default);

    /// <summary>Writes a failure rule's switching off of a pipeline, and nothing else; no person asks for it (FDW-11040).</summary>
    /// <param name="disabled">The pipeline, when the rule switched it off and on which run.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Success, or why it was not written.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result> DisableByFailureRule(IFailureRuleDisabledPipeline disabled, CancellationToken cancellationToken = default);
}
