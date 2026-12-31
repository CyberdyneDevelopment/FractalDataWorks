using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Fdw.Messages;
using Fdw.Testing.DataTests.Abstractions.Logging;
using Gherkin;
using Microsoft.Extensions.Logging;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>
/// Gherkin's own dialect of a language, from the <c>Gherkin</c> package's language data: the structural words (Feature, Rule, Background,
/// Scenario, Scenario Outline, Examples) a data test dialect keeps, and no keyword may take.
/// </summary>
internal static class DataTestStructuralWords
{
    /// <summary>Gets Gherkin's dialect of <paramref name="language"/>, or records that Gherkin does not know it.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="keywords">The keywords, to say which one states words in the language.</param>
    /// <param name="language">The language.</param>
    /// <param name="problems">Where a problem is recorded.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="dialect">Gherkin's dialect, when it knows the language.</param>
    /// <returns><see langword="true"/> when Gherkin knows the language.</returns>
    public static bool TryGetGherkinDialect<TOwner>(List<IDataTestKeyword> keywords, string language, List<IGenericMessage> problems,
        ILogger<TOwner> logger, [NotNullWhen(true)] out GherkinDialect? dialect)
    {
        try
        {
            dialect = new GherkinDialectProvider().GetDialect(language, location: null);
            return true;
        }
        catch (NoSuchLanguageException ex)
        {
            var keyword = keywords.First(declared => declared.Languages.Contains(language, StringComparer.Ordinal));
            problems.Add(DataTestVocabularyLog<TOwner>.LanguageUnknown(logger, keyword.Name, language, ex.Message));
            dialect = null;
            return false;
        }
    }

    /// <summary>Gets each structural word of a dialect with the structure it opens, without regard to case.</summary>
    /// <param name="dialect">Gherkin's dialect of a language.</param>
    /// <returns>Word to structure.</returns>
    public static Dictionary<string, string> All(GherkinDialect dialect)
    {
        var words = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        Add(words, "Feature", dialect.FeatureKeywords);
        Add(words, "Rule", dialect.RuleKeywords);
        Add(words, "Background", dialect.BackgroundKeywords);
        Add(words, "Scenario", dialect.ScenarioKeywords);
        Add(words, "Scenario Outline", dialect.ScenarioOutlineKeywords);
        Add(words, "Examples", dialect.ExamplesKeywords);
        return words;
    }

    private static void Add(Dictionary<string, string> words, string structure, string[] keywords)
    {
        foreach (var keyword in keywords.Select(keyword => keyword.Trim()).Where(keyword => !words.ContainsKey(keyword)))
            words[keyword] = structure;
    }
}
