using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Scheduling.Abstractions.Configuration;

/// <summary>
/// Reports how many fires of a schedule in a row failed to the evaluations that judge it (FDW-6144): the evaluations attached to the schedule and the tenant-wide evaluations of the tenant, each judged
/// against this schedule. The scheduler's recorder calls it after a fire's outcome is written.
/// </summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IScheduleFailureReporter
{
    /// <summary>Judges a fire of the schedule against the evaluations that judge it (FDW-9494).</summary>
    /// <param name="fire">The fire, as the recorder wrote it.</param>
    /// <param name="cancellationToken">Cancels the calls.</param>
    /// <returns>Success when the evaluations were judged (whether or not any fired); a failure when they could not be read or judged.</returns>
    Task<Result> Report(ScheduleFireReport fire, CancellationToken cancellationToken = default);
}
