using System;

namespace Fdw.Services.DataTests.Clients.Models;

/// <summary>The run that was submitted; its scenarios run after this answer.</summary>
public sealed class SubmitDataTestRunResponse
{
    /// <summary>Gets or sets the run's id.</summary>
    public Guid RunId { get; set; }
}
