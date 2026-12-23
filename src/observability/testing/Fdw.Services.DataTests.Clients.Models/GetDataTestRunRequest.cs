using System;

namespace Fdw.Services.DataTests.Clients.Models;

/// <summary>Reads one data test run.</summary>
public sealed class GetDataTestRunRequest
{
    /// <summary>Gets or sets the run's id, from the route.</summary>
    public Guid Id { get; set; }
}
