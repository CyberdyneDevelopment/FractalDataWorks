using System.Collections.Generic;

namespace Fdw.Services.DataTests.Clients.Models;

/// <summary>The saved suite, with the steps no keyword reads.</summary>
public sealed class SaveDataTestSuiteResponse
{
    /// <summary>Gets or sets the suite's name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the steps no keyword reads; empty when every step is read.</summary>
    public IList<DataTestUndefinedStepResponse> UndefinedSteps { get; set; } = [];
}
