namespace Fdw.Services.Scheduling.Abstractions.Configuration;

/// <summary>
/// Where a schedule's fires are kept (FDW-9505): the container beside the schedule's own, whose name is the schedule container's with "History" after it.
/// </summary>
/// <remarks>
/// One rule for the write and the read: the fire recorder writes the history row here, and a scheduling service's history read reads it here, so the two
/// cannot drift apart. It was a suffix each of them held on its own.
/// </remarks>
public static class ScheduleHistoryContainers
{
    private const string Suffix = "History";

    /// <summary>The history container of a schedule container.</summary>
    /// <param name="scheduleContainerName">The schedule's container.</param>
    /// <returns>The container its fires are kept in.</returns>
    public static string Of(string scheduleContainerName) => string.Concat(scheduleContainerName, Suffix);
}
