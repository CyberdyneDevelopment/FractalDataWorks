using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Etl.Execution.Claims;

/// <summary>Reads whether a run holds its durable claim, for a process that does not run it itself.</summary>
public interface IPipelineRunClaimReader
{
    /// <summary>Reads whether a run holds a claim, or waits for one, whose lease has not lapsed.</summary>
    /// <remarks>The read renews no lease. The claims it finds lapsed go to the recovery, as with every call of the claim procedures.</remarks>
    /// <param name="tenantId">The run's tenant.</param>
    /// <param name="executionId">The run.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>True when a process has the run, false when no claim of it is left; or the failure.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result<bool>> IsHeld(Guid tenantId, Guid executionId, CancellationToken cancellationToken = default);
}
