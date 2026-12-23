using System.Collections.Generic;

namespace Fdw.Services.DataTests.Clients.Models;

/// <summary>Saves a data test suite under its name, creating it or writing a new version of it.</summary>
public sealed class SaveDataTestSuiteRequest
{
    /// <summary>Gets or sets the suite's name, from the route.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets who owns the suite.</summary>
    public string Owner { get; set; } = string.Empty;

    /// <summary>Gets or sets the Gherkin language of the text, for example <c>en</c>.</summary>
    public string Language { get; set; } = string.Empty;

    /// <summary>Gets or sets the feature text.</summary>
    public string FeatureText { get; set; } = string.Empty;

    /// <summary>Gets or sets the suite's tags.</summary>
    public IList<string> Tags { get; set; } = [];
}
