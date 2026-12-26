using System;
using System.Globalization;
using Fdw.Services.Scheduling.Abstractions.Configuration;

namespace Fdw.Services.Scheduling.Abstractions;

/// <summary>The text a scheduling engine holds a schedule under: the schedule's Id (FDW-10876).</summary>
/// <remarks>A name is unique only within a tenant, and an engine holds the schedules of every tenant.</remarks>
public static class ScheduleKeys
{
    private const string IdFormat = "D";

    /// <summary>The key of a schedule.</summary>
    /// <param name="schedule">The schedule.</param>
    /// <returns>The schedule's Id as text.</returns>
    public static string Of(IScheduleImplementationConfiguration schedule)
        => schedule.Id.ToString(IdFormat, CultureInfo.InvariantCulture);

    /// <summary>Reads the Id a key holds.</summary>
    /// <param name="key">The key.</param>
    /// <param name="scheduleId">The schedule's Id.</param>
    /// <returns>False when the key is not an Id.</returns>
    public static bool TryRead(string key, out Guid scheduleId) => Guid.TryParseExact(key, IdFormat, out scheduleId);
}
