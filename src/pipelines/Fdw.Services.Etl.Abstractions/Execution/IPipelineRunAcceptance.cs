using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Etl.Abstractions.Execution;

/// <summary>Stores everything the host keeps of a pipeline run in one transaction (FDW-10331).</summary>
public interface IPipelineRunAcceptance
{
    /// <summary>Looks for the run an earlier call for the same fire started.</summary>
    /// <param name="key">The key of the fire.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The run, or none. A failure when the key has expired, has no run, or cannot be read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result<Guid?>> EarlierRun(PipelineFireKey key, CancellationToken cancellationToken = default);

    /// <summary>Stores a run.</summary>
    /// <param name="run">The run.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The accepted run, or the run an earlier call for the same fire stored.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result<PipelineRunAccepted>> Accept(PipelineRunToAccept run, CancellationToken cancellationToken = default);

    /// <summary>Takes back an accepted run that could not be started, so its fire can be retried.</summary>
    /// <param name="executionId">The run.</param>
    /// <param name="code">The result code of the closed run.</param>
    /// <param name="reason">Why the run was not started.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A failure when the run has started or could not be closed; the host then runs it.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result> Refuse(Guid executionId, string code, string? reason, CancellationToken cancellationToken = default);
}
