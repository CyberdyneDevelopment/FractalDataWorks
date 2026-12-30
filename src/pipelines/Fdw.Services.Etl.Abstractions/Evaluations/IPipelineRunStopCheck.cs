using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Execution;

namespace Fdw.Services.Etl.Abstractions.Evaluations;

/// <summary>
/// Says whether a run that arrives is taken (FDW-3161). An evaluation on waiting runs can stop new runs while it fires; a run it stops is not queued, and its caller is
/// told the server is busy and why.
/// </summary>
public interface IPipelineRunStopCheck
{
    /// <summary>Checks a run that arrives against the evaluations that apply to its schedule and its pipeline.</summary>
    /// <param name="request">The run that arrives.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether the run is stopped and by which evaluation; a failure naming the configuration that cannot be read or is stated wrongly.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result<PipelineRunStopCheck>> Check(PipelineExecutionRequest request, CancellationToken cancellationToken = default);
}
