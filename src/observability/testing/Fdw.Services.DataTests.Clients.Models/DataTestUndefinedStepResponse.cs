namespace Fdw.Services.DataTests.Clients.Models;

/// <summary>A step of a saved suite that no keyword reads.</summary>
public sealed class DataTestUndefinedStepResponse
{
    /// <summary>Gets or sets the scenario the step is in.</summary>
    public string Scenario { get; set; } = string.Empty;

    /// <summary>Gets or sets the line of the feature text the step is written on, counted from 1.</summary>
    public long Line { get; set; }

    /// <summary>Gets or sets the step's text.</summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>Gets or sets why no keyword reads it.</summary>
    public string Reason { get; set; } = string.Empty;
}
