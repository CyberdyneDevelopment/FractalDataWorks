using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Pipelines.Clients.Abstractions;

namespace Fdw.Services.Scheduling.Abstractions.Configuration;

/// <summary>
/// Gives the job client a schedule's fires are sent through: over the connection the schedule names, or over the scheduler host's
/// default dispatch connection when it names none.
/// </summary>
/// <remarks>
/// Why the schedule holds the target and the host holds the default: which host runs a pipeline can differ from one schedule to the
/// next (a schedule whose pipeline runs on the API host beside one whose pipeline runs on the ETL host), so the choice is the
/// schedule's; where a schedule that makes no choice goes is how the scheduler host is set up, so that is the host's own row.
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IScheduleDispatchTarget
{
    /// <summary>
    /// Gets the job client <paramref name="schedule"/>'s fires are sent through.
    /// </summary>
    /// <param name="schedule">The firing schedule, as read.</param>
    /// <param name="cancellationToken">A token to cancel the reads.</param>
    /// <returns>The client, or the failure that says why the schedule's connection, or the host's default, cannot be used.</returns>
    Task<Result<IPipelineJobClient>> Get(IScheduleImplementationConfiguration schedule, CancellationToken cancellationToken = default);
}
