namespace Fdw.Services.Scheduling.Clients.Abstractions;

/// <summary>A schedule an event should have fired and did not (FDW-8220), with the code and text of the reason.</summary>
public class ScheduleNotFired
{
    /// <summary>Gets or sets the schedule's name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the code of the reason, when the reason carries one.</summary>
    public string? Code { get; set; }

    /// <summary>Gets or sets the text of the reason.</summary>
    public string Message { get; set; } = string.Empty;
}
