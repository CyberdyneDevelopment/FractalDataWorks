using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.DataTests.Runs;

/// <summary>Runs saved data test suites as <c>Test</c> runs of the run record.</summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IDataTestRuns
{
    /// <summary>
    /// Runs a saved suite now, as the caller in the caller's tenant: one run item for the suite, one child item for each scenario,
    /// and an event for each scenario that did not pass. The run is cancelled through the run control like any other run.
    /// </summary>
    /// <param name="suiteName">The saved suite.</param>
    /// <param name="triggerSource">What asked for the run, as the run record states it.</param>
    /// <param name="cancellationToken">Cancels the run; what ran stays recorded.</param>
    /// <returns>The run and its scenarios' results. A failure says the suite could not be run or recorded, not that a test failed.</returns>
    Task<Result<DataTestRun>> Run(string suiteName, string triggerSource, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records a run of a saved suite and answers with its id; the scenarios run on this host after the call returns, as the caller
    /// in the caller's tenant.
    /// </summary>
    /// <param name="suiteName">The saved suite.</param>
    /// <param name="triggerSource">What asked for the run, as the run record states it.</param>
    /// <param name="cancellationToken">Cancels the submit; a run already answered with is cancelled through the run control.</param>
    /// <returns>The run's id. A failure records no run.</returns>
    Task<Result<Guid>> Submit(string suiteName, string triggerSource, CancellationToken cancellationToken = default);

    /// <summary>Reads a run from the run record, running or ended.</summary>
    /// <param name="executionId">The run.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The run with its scenarios and steps; a failure when the caller reaches no data test run of that id.</returns>
    Task<Result<DataTestRunReport>> Read(Guid executionId, CancellationToken cancellationToken = default);
}
