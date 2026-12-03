using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Etl.Logging;
using Fdw.Services.Etl.Pipelines.Loads;
using Fdw.Services.Pipelines.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// The judgment of a started pipeline (FDW-8530): reads the values the start gives the pipeline as the run reads them, reads what the pipeline then reaches, and asks the one
/// authority whether the run's roles may reach it, as the run acts.
/// </summary>
/// <remarks>
/// Why the same steps as a trigger: the values come before the reach because a source may name its data set by a parameter, and the reach is read from the pipeline's
/// components rendered with those values exactly as the run builds them. Only a graph pipeline has a reading of what it reaches; any other is refused, not guessed at.
/// </remarks>
public sealed class PipelineRunStartJudgment : IPipelineRunStartJudgment
{
    private readonly PipelineRunAuthority _authority;
    private readonly ILogger<PipelineRunStartJudgment> _logger;

    /// <summary>Initializes a new instance of the <see cref="PipelineRunStartJudgment"/> class.</summary>
    /// <param name="authority">The one judgment of what a run's roles may reach.</param>
    /// <param name="logger">The logger.</param>
    public PipelineRunStartJudgment(PipelineRunAuthority authority, ILogger<PipelineRunStartJudgment>? logger = null)
    {
        _authority = authority;
        _logger = logger ?? NullLogger<PipelineRunStartJudgment>.Instance;
    }

    /// <inheritdoc />
    public async Task<IGenericResult> Judge(PipelineRunStart start, IPipelineImplementationConfiguration pipeline, CancellationToken cancellationToken = default)
    {
        if (pipeline is not GraphPipelineConfiguration graph)
            return GenericResult.Failure(PipelineRunStartLog.PipelineReachNotReadable(_logger, pipeline.Name));

        var values = PipelineRunParameterValues.Resolve((pipeline as IDeclaresRunParameters)?.DeclaredRunParameters, start.Parameters, _logger);
        if (values.IsFailure || values.Value is null)
            return values;

        var reach = PipelineReach.Of(graph, values.Value, _logger);
        if (reach.IsFailure || reach.Value is null)
            return reach;

        return await _authority.AuthorizeScheduled(reach.Value, start.RunRoles, start.TenantId, start.PersonId, _logger, cancellationToken).ConfigureAwait(false);
    }
}
