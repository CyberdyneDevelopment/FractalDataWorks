using System.Collections.Generic;
using System.Linq;
using Fdw.Results;
using Fdw.Services.DataTests.Configuration;
using Fdw.Services.DataTests.Logging;
using Fdw.Testing.DataTests.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.DataTests;

/// <summary>Reads a suite's Gherkin text with the keyword vocabulary, and makes its cases (FDW-9687).</summary>
public static class DataTestSuiteText
{
    /// <summary>Reads the text of <paramref name="suite"/>.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>The document, with the steps no keyword reads listed on it; a failure when the suite states no text or language, or Gherkin cannot parse the text.</returns>
    public static IGenericResult<DataTestDocument> Read(IDataTestSuiteImplementationConfiguration suite, ILogger logger)
    {
        if (string.IsNullOrWhiteSpace(suite.FeatureText))
            return GenericResult<DataTestDocument>.Failure(DataTestSuiteLog.FeatureTextMissing(logger, suite.Name));
        if (string.IsNullOrWhiteSpace(suite.Language))
            return GenericResult<DataTestDocument>.Failure(DataTestSuiteLog.LanguageMissing(logger, suite.Name));

        var vocabulary = DataTestVocabulary.FromKeywords(logger);
        return vocabulary.IsFailure
            ? vocabulary.ToNewResult<DataTestDocument>()
            : DataTestFeatureReader.Read(vocabulary.Value!, new DataTestSource(suite.Name, suite.FeatureText, suite.Language), logger);
    }

    /// <summary>Makes the cases of a read text: one for each scenario and each Examples row, in the order the text gives them.</summary>
    /// <param name="document">The read text.</param>
    /// <returns>The cases.</returns>
    public static IList<DataTestCaseConfiguration> Cases(DataTestDocument document) =>
        [.. document.Pickles.Select((pickle, ordinal) => new DataTestCaseConfiguration { Name = pickle.Name, Ordinal = ordinal })];
}
