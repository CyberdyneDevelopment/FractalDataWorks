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
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="suite">The suite.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>The document, with the steps no keyword reads listed on it; a failure when the suite states no text or language, or Gherkin cannot parse the text.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public static Result<DataTestDocument> Read<TOwner>(IDataTestSuiteImplementationConfiguration suite, ILogger<TOwner> logger)
    {
        if (string.IsNullOrWhiteSpace(suite.FeatureText))
            return Failure.From(DataTestSuiteLog<TOwner>.FeatureTextMissing(logger, suite.Name));
        if (string.IsNullOrWhiteSpace(suite.Language))
            return Failure.From(DataTestSuiteLog<TOwner>.LanguageMissing(logger, suite.Name));

        var vocabulary = DataTestVocabulary.FromKeywords(logger);
        return !vocabulary.HasSucceeded(out var vocabularyValue) || vocabularyValue is not { } keywords
            ? vocabulary.PassUp<DataTestDocument>()
            : DataTestFeatureReader.Read(keywords, new DataTestSource(suite.Name, suite.FeatureText, suite.Language), logger);
    }

    /// <summary>Makes the cases of a read text: one for each scenario and each Examples row, in the order the text gives them.</summary>
    /// <param name="document">The read text.</param>
    /// <returns>The cases.</returns>
    public static IList<DataTestCaseConfiguration> Cases(DataTestDocument document) =>
        [.. document.Pickles.Select((pickle, ordinal) => new DataTestCaseConfiguration { Name = pickle.Name, Ordinal = ordinal })];
}
