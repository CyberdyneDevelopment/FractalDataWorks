using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Pipelines.Abstractions;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// Judges what a pipeline started by another run reaches before the run is handed on (FDW-8530): the one judgment every start is given, the same one a start by a person, a
/// schedule or a webhook is given (<see cref="PipelineRunAuthority"/>).
/// </summary>
/// <remarks>
/// The run acts as its starter does (its tenant, its run roles and the person it acts as), so a started pipeline never reaches more than the run that started it was allowed to.
/// A host that starts runs by runs registers it with the ETL run services; a starter built without it refuses every start.
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IPipelineRunStartJudgment
{
    /// <summary>Judges the reach of a started pipeline.</summary>
    /// <param name="start">The start, as the starting run states it.</param>
    /// <param name="pipeline">The pipeline to start, read whole.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>Success when the run's roles reach everything the pipeline uses; the refusal when not.</returns>
    Task<Result> Judge(PipelineRunStart start, IPipelineImplementationConfiguration pipeline, CancellationToken cancellationToken = default);
}
