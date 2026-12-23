using System.Collections.Generic;
using Fdw.Configuration;

namespace Fdw.Services.DataTests.Configuration;

/// <summary>A data test suite as it is kept: its Gherkin text, its owner, its tags and the cases made from the text (FDW-9687).</summary>
public interface IDataTestSuiteImplementationConfiguration : IImplementationConfiguration
{
    /// <summary>Gets or sets who owns the suite.</summary>
    string Owner { get; set; }

    /// <summary>Gets or sets the suite's Gherkin text.</summary>
    string FeatureText { get; set; }

    /// <summary>Gets or sets the language the text's keywords are read in when the text states none.</summary>
    string Language { get; set; }

    /// <summary>Gets or sets the suite's tags.</summary>
    IList<DataTestSuiteTagConfiguration> Tags { get; set; }

    /// <summary>Gets or sets the suite's cases, made from <see cref="FeatureText"/> when the suite saves.</summary>
    IList<DataTestCaseConfiguration> Cases { get; set; }
}
