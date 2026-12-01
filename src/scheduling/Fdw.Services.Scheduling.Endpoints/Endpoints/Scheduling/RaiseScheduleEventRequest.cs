using System.ComponentModel.DataAnnotations;

namespace Fdw.Services.Scheduling.Endpoints;

/// <summary>The route of a raised schedule event (FDW-8220).</summary>
public class RaiseScheduleEventRequest
{
    /// <summary>Gets or sets the event's name, exactly as the Event schedules state it.</summary>
    [Required]
    public string EventName { get; set; } = string.Empty;
}
