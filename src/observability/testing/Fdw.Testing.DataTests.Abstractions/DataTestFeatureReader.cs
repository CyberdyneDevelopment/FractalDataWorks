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
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="vocabulary">The keywords, checked.</param>
    /// <param name="source">The text, where it came from and its language.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>
    /// The document, its Undefined steps among its pickles' steps; or the refusal when the text is not Gherkin, holds no Feature or is in a language
    /// no keyword states words for.
    /// </returns>
    [ReturnsResultCodes(91010)]
    [ReturnsResultCodeRange(21101, 21103)]
    public static Result<DataTestDocument> Read<TOwner>(DataTestVocabulary vocabulary, DataTestSource source, ILogger<TOwner> logger)
    {
        if (!vocabulary.Reads(source.Language))
            return Failure.From(DataTestReaderLog<TOwner>.LanguageNotRead(
                logger, source.Uri, source.Language, string.Join(", ", vocabulary.Languages)));

        var parsed = Parse(vocabulary, source, logger);
        if (!parsed.HasSucceeded(out var parsedValue)) return parsed.PassUp<DataTestDocument>();

        // Why one id generator: the pickles refer to the document's steps and rows by id, and an incrementing one keeps reading pure.
        var ids = new IncrementingIdGenerator();
        var gherkin = new AstMessagesConverter(ids).ConvertGherkinDocumentToEventArgs(parsedValue!, source.Uri);
        if (gherkin.Feature is null) return Failure.From(DataTestReaderLog<TOwner>.NoFeature(logger, source.Uri));

        var steps = StepsById(gherkin.Feature);
        var pickles = new PickleCompiler(ids).Compile(gherkin).Select(pickle => DataTestPickleBinder.Bind(vocabulary, pickle, steps, logger)).ToList();
        DataTestReaderLog<TOwner>.FeatureRead(logger, source.Uri, pickles.Count, pickles.Sum(pickle => pickle.Steps.Count),
            pickles.Sum(pickle => pickle.Steps.Count(step => step.IsUndefined)));
        return Result<DataTestDocument>.Succeeded(new DataTestDocument(gherkin, pickles));
    }

    [ReturnsResultCodes(21102)]
    private static Result<AstDocument> Parse<TOwner>(DataTestVocabulary vocabulary, DataTestSource source, ILogger<TOwner> logger)
    {
        try
        {
            using var reader = new StringReader(source.Text);
            return Result<AstDocument>.Succeeded(new Parser().Parse(
                new TokenScanner(reader), new DataTestTokenMatcher(new DataTestDialectProvider(vocabulary, source.Language))));
        }
        catch (CompositeParserException ex)
        {
            return Failure.From(DataTestReaderLog<TOwner>.NotGherkin(
                logger, source.Uri, string.Join("; ", ex.Errors.Select(error => error.Message))));
        }
        catch (ParserException ex)
        {
            return Failure.From(DataTestReaderLog<TOwner>.NotGherkin(logger, source.Uri, ex.Message));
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
