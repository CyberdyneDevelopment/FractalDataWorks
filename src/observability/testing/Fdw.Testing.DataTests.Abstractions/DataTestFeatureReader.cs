using System.Collections.Generic;
using System.IO;
using System.Linq;
using Fdw.Results;
using Fdw.Testing.DataTests.Abstractions.Logging;
using Gherkin;
using Gherkin.CucumberMessages;
using Gherkin.CucumberMessages.Pickles;
using Io.Cucumber.Messages.Types;
using Microsoft.Extensions.Logging;
using AstDocument = Gherkin.Ast.GherkinDocument;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>
/// Reads a data test feature text into a <see cref="DataTestDocument"/> (FDW-9686): the Cucumber Gherkin parser reads it by the keywords'
/// dialects, the document is turned into Cucumber messages, the pickles are compiled (Background steps put before each scenario's, a Scenario
/// Outline's Examples rows put in), and each pickle step is bound by its keyword. Pure: no I/O, no clock.
/// </summary>
public static class DataTestFeatureReader
{
    /// <summary>Reads a feature text.</summary>
    /// <param name="vocabulary">The keywords, checked.</param>
    /// <param name="source">The text, where it came from and its language.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>
    /// The document, its Undefined steps among its pickles' steps; or the refusal when the text is not Gherkin, holds no Feature or is in a language
    /// no keyword states words for.
    /// </returns>
    public static IGenericResult<DataTestDocument> Read(DataTestVocabulary vocabulary, DataTestSource source, ILogger logger)
    {
        if (!vocabulary.Reads(source.Language))
            return GenericResult<DataTestDocument>.Failure(DataTestReaderLog.LanguageNotRead(
                logger, source.Uri, source.Language, string.Join(", ", vocabulary.Languages)));

        var parsed = Parse(vocabulary, source, logger);
        if (parsed.IsFailure) return parsed.ToNewResult<DataTestDocument>();

        // Why one id generator: the pickles refer to the document's steps and rows by id, and an incrementing one keeps reading pure.
        var ids = new IncrementingIdGenerator();
        var gherkin = new AstMessagesConverter(ids).ConvertGherkinDocumentToEventArgs(parsed.Value!, source.Uri);
        if (gherkin.Feature is null) return GenericResult<DataTestDocument>.Failure(DataTestReaderLog.NoFeature(logger, source.Uri));

        var steps = StepsById(gherkin.Feature);
        var pickles = new PickleCompiler(ids).Compile(gherkin).Select(pickle => DataTestPickleBinder.Bind(vocabulary, pickle, steps, logger)).ToList();
        DataTestReaderLog.FeatureRead(logger, source.Uri, pickles.Count, pickles.Sum(pickle => pickle.Steps.Count),
            pickles.Sum(pickle => pickle.Steps.Count(step => step.IsUndefined)));
        return GenericResult<DataTestDocument>.Success(new DataTestDocument(gherkin, pickles));
    }

    private static IGenericResult<AstDocument> Parse(DataTestVocabulary vocabulary, DataTestSource source, ILogger logger)
    {
        try
        {
            using var reader = new StringReader(source.Text);
            return GenericResult<AstDocument>.Success(new Parser().Parse(
                new TokenScanner(reader), new DataTestTokenMatcher(new DataTestDialectProvider(vocabulary, source.Language))));
        }
        catch (CompositeParserException ex)
        {
            return GenericResult<AstDocument>.Failure(DataTestReaderLog.NotGherkin(
                logger, source.Uri, string.Join("; ", ex.Errors.Select(error => error.Message))));
        }
        catch (ParserException ex)
        {
            return GenericResult<AstDocument>.Failure(DataTestReaderLog.NotGherkin(logger, source.Uri, ex.Message));
        }
    }

    private static Dictionary<string, Step> StepsById(Feature feature)
    {
        var steps = new Dictionary<string, Step>(System.StringComparer.Ordinal);
        foreach (var child in feature.Children)
        {
            Add(steps, child.Background?.Steps);
            Add(steps, child.Scenario?.Steps);
            foreach (var ruleChild in child.Rule?.Children ?? [])
            {
                Add(steps, ruleChild.Background?.Steps);
                Add(steps, ruleChild.Scenario?.Steps);
            }
        }

        return steps;
    }

    private static void Add(Dictionary<string, Step> steps, List<Step>? from)
    {
        foreach (var step in from ?? [])
            steps[step.Id] = step;
    }
}
