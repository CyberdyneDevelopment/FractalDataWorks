using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Testing.Results.Abstractions;

/// <summary>
/// Where a run's scenario results are kept (FDW-9685): the seam the reading is handed to. It records a run with its scenarios (by place key),
/// one result for each, and the tags each ran with. TechCom keeps them in its own tables; FDW's data tests (FDW-9684) keep them in OpsDb.
/// </summary>
/// <typeparam name="TContext">
/// What the store needs of the run that the result file does not say, stated by its owner: TechCom's report (its company, build, commit and the
/// items its tags name), a data test's execution.
/// </typeparam>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IScenarioResultStore<in TContext>
{
    /// <summary>
    /// Records a run: the run, the scenarios it has not seen before, one result for each scenario and the tags each ran with, all or nothing.
    /// </summary>
    /// <param name="context">The run as the store's owner states it.</param>
    /// <param name="run">The run's reading with each scenario placed.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>What was kept, or a failure that says why nothing was.</returns>
    Task<Result<ScenarioRunRecorded>> Record(TContext context, ScenarioRun run, CancellationToken cancellationToken = default);
}
