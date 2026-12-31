using System;

namespace Fdw.Services.Etl.Scenarios.Tests.Steps;

/// <summary>What one scenario of rights at a save made (FDW-11040).</summary>
internal sealed class RightsAtASaveState
{
    /// <summary>Gets or sets the pipeline's name.</summary>
    internal string? Pipeline { get; set; }

    /// <summary>Gets or sets the organization of the pipeline.</summary>
    internal Guid Organization { get; set; }

    /// <summary>Gets or sets the schedule's name.</summary>
    internal string? Schedule { get; set; }

    /// <summary>Gets or sets the schedule's id.</summary>
    internal Guid ScheduleId { get; set; }

    /// <summary>Gets or sets the workspace's name.</summary>
    internal string? Workspace { get; set; }

    /// <summary>Gets or sets the last answer.</summary>
    internal Answer? Last { get; set; }

    internal string Made => Pipeline ?? throw new InvalidOperationException("The scenario uses the pipeline before it made one.");
}
