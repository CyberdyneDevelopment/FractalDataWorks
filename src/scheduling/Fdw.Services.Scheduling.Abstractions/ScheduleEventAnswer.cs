using System.Collections.Generic;

namespace Fdw.Services.Scheduling.Clients.Abstractions;

/// <summary>
/// What raising a schedule event did (FDW-8220): the schedules it fired and the ones it could not, each with its reason. An event no schedule waits
/// for fires nothing and is not an error.
/// </summary>
public class ScheduleEventAnswer
{
    /// <summary>Gets or sets the event that was raised.</summary>
    public string EventName { get; set; } = string.Empty;

    /// <summary>Gets or sets the names of the schedules the event fired.</summary>
    public IList<string> Fired { get; set; } = [];

    /// <summary>Gets or sets the schedules waiting for the event that could not be fired, each with why.</summary>
    public IList<ScheduleNotFired> NotFired { get; set; } = [];
}
