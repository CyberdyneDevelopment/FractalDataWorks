using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>Stops a run that is in flight, for an evaluation consequence (FDW-3936). The host that runs pipelines registers it.</summary>
public interface IRunStopper
{
    /// <summary>Stops a run; its records end Cancelled with the reason.</summary>
    /// <param name="runId">The run.</param>
    /// <param name="reason">Why it is stopped; the run message carries it.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Success, or a failure when the run is not held by this host.</returns>
    [ReturnsResultCodeRange(20000, 59999)]
    [ReturnsResultCodeRange(70000, 119999)]
    Task<Result> Stop(Guid runId, string reason, CancellationToken cancellationToken = default);
}
