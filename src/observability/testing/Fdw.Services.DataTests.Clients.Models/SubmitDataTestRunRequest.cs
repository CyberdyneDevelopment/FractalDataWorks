namespace Fdw.Services.DataTests.Clients.Models;

/// <summary>Submits a run of a saved data test suite.</summary>
public sealed class SubmitDataTestRunRequest
{
    /// <summary>Gets or sets the suite's name, from the route.</summary>
    public string Name { get; set; } = string.Empty;
}
