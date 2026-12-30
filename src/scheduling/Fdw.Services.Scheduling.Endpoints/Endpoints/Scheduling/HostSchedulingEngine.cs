using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Scheduling.Abstractions;

namespace Fdw.Services.Scheduling.Endpoints;

/// <summary>
/// The one scheduling engine a host runs, as the scheduling endpoints that fire a schedule find it (FDW-8219, FDW-8220).
/// </summary>
/// <remarks>
/// Why exactly one: the scheduler rows give no column saying which engine owns a schedule, so a host whose configuration gives it none, or more than
/// one, is refused with the caller's own code rather than one picked.
/// </remarks>
internal static class HostSchedulingEngine
{
    /// <summary>Finds the host's one engine.</summary>
    /// <param name="schedulers">The provider of the host's scheduling engines.</param>
    /// <param name="notOne">The refusal for a host with none or more than one, given how many it has.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The engine, or why there is no single one; a failed or cancelled lookup is passed up as it came.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    [ReturnsResultCodes(10010)]
    public static async Task<Result<IFrameworkSchedulingService>> One(
        ISchedulerServiceProvider schedulers, Func<int, IGenericMessage> notOne, CancellationToken cancellationToken = default)
    {
        var engines = await schedulers.Get(cancellationToken).ConfigureAwait(false);
        if (!engines.HasSucceeded(out var enginesValue))
        {
            return engines.PassUp<IFrameworkSchedulingService>();
        }

        if (enginesValue is not { } found)
        {
            return Failure.From(engines.NoValueReason());
        }

        return found.Count == 1
            ? Result<IFrameworkSchedulingService>.Succeeded(found[0])
            : Failure.From(notOne(found.Count));
    }
}
