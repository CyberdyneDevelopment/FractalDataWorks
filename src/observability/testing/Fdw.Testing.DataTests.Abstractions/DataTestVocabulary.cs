using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Testing.DataTests.Abstractions.Logging;
using Gherkin;
using Microsoft.Extensions.Logging;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>
/// The data test keywords a host reads features by, checked (FDW-9686): every word read by exactly one keyword, no word one of Gherkin's
/// structural words, every language one Gherkin knows, every phrase readable. From them it builds one Gherkin dialect per language, which the
/// Cucumber parser reads step lines by.
/// </summary>
/// <remarks>
/// <see cref="Build"/> is the registration check. A host builds its vocabulary at start and stops when the build fails: each problem is a Critical
/// message, and every problem is reported, not only the first.
/// </remarks>
public sealed class DataTestVocabulary
{
    private readonly Dictionary<string, GherkinDialect> _dialects;
    private readonly Dictionary<string, Dictionary<string, IDataTestKeyword>> _words;

    private DataTestVocabulary(
        List<IDataTestKeyword> keywords,
        Dictionary<string, GherkinDialect> dialects,
        Dictionary<string, Dictionary<string, IDataTestKeyword>> words)
    {
        Keywords = keywords;
        _dialects = dialects;
        _words = words;
    }

    /// <summary>Gets the keywords.</summary>
    public IReadOnlyList<IDataTestKeyword> Keywords { get; }

    /// <summary>Gets the languages a feature can be written in: those the keywords state words for.</summary>
    public IReadOnlyList<string> Languages => [.. _dialects.Keys.OrderBy(language => language, StringComparer.Ordinal)];

    /// <summary>Builds the vocabulary of every option of <see cref="DataTestKeywords"/>.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="logger">The logger.</param>
    /// <returns>The vocabulary, or every problem that stops it.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public static Result<DataTestVocabulary> FromKeywords<TOwner>(ILogger<TOwner> logger) => Build(DataTestKeywords.All(), logger);

    /// <summary>
    /// Checks <paramref name="keywords"/> and builds their vocabulary. Any keyword can take part, as one a host builds at run time for a formula,
    /// not only an option of <see cref="DataTestKeywords"/>.
    /// </summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="keywords">The keywords.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>The vocabulary, or a failure carrying a Critical message for every problem found.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public static Result<DataTestVocabulary> Build<TOwner>(IEnumerable<IDataTestKeyword> keywords, ILogger<TOwner> logger)
    {
        var declared = keywords.ToList();
        if (declared.Count == 0) return Failure.From(DataTestVocabularyLog<TOwner>.NoKeywords(logger));

        var languages = declared.SelectMany(keyword => keyword.Languages).Distinct(StringComparer.Ordinal).ToList();
        var problems = new List<IGenericMessage>();
        problems.AddRange(KeywordProblems(declared, languages, logger));

        var dialects = new Dictionary<string, GherkinDialect>(StringComparer.Ordinal);
        var words = new Dictionary<string, Dictionary<string, IDataTestKeyword>>(StringComparer.Ordinal);
        foreach (var language in languages)
        {
            if (!DataTestStructuralWords.TryGetGherkinDialect(declared, language, problems, logger, out var gherkin)) continue;
            var dialectWords = new DataTestDialectWords();
            words[language] = LanguageWords(declared, language, gherkin, dialectWords, problems, logger);
            dialects[language] = new GherkinDialect(language, gherkin.FeatureKeywords, gherkin.RuleKeywords, gherkin.BackgroundKeywords,
                gherkin.ScenarioKeywords, gherkin.ScenarioOutlineKeywords, gherkin.ExamplesKeywords, dialectWords.ContextWords,
                dialectWords.ActionWords, dialectWords.OutcomeWords, dialectWords.ConjunctionWords, []);
        }

        if (problems.Count > 0) return Failure.From(problems);
        DataTestVocabularyLog<TOwner>.VocabularyBuilt(logger, declared.Count, string.Join(", ", languages));
        return Result<DataTestVocabulary>.Succeeded(new DataTestVocabulary(declared, dialects, words));
    }

    /// <summary>Whether a feature can be written in <paramref name="language"/>.</summary>
    /// <param name="language">The language.</param>
    /// <returns><see langword="true"/> when some keyword states words in it.</returns>
    public bool Reads(string language) => _dialects.ContainsKey(language);

    /// <summary>Gets the keyword a step's first word is, in a language, as the parser matched it (case and all).</summary>
    /// <param name="language">The feature's language.</param>
    /// <param name="word">The word, with no trailing space.</param>
    /// <param name="keyword">The keyword, when one reads the word.</param>
    /// <returns><see langword="true"/> when a keyword reads the word.</returns>
    public bool TryGetKeyword(string language, string word, [NotNullWhen(true)] out IDataTestKeyword? keyword)
    {
        keyword = null;
        if (!_words.TryGetValue(language, out var words) || !words.TryGetValue(word, out var found)) return false;
        if (!found.WordsIn(language).Contains(word, StringComparer.Ordinal)) return false;
        keyword = found;
        return true;
    }

    /// <summary>Gets the Gherkin dialect of a language the vocabulary reads.</summary>
    /// <param name="language">A language <see cref="Reads"/> answers for.</param>
    /// <returns>The dialect.</returns>
    internal GherkinDialect DialectFor(string language) => _dialects[language];

    private static IEnumerable<IGenericMessage> KeywordProblems<TOwner>(List<IDataTestKeyword> keywords, List<string> languages, ILogger<TOwner> logger)
    {
        foreach (var keyword in keywords)
        {
            if (!languages.Any(language => keyword.WordsIn(language).Count > 0))
                yield return DataTestVocabularyLog<TOwner>.KeywordHasNoWords(logger, keyword.Name);
            if (!keyword.Role.TakesPredecessorKeyword && keyword.Phrases.Count == 0)
                yield return DataTestVocabularyLog<TOwner>.KeywordHasNoPhrases(logger, keyword.Name, keyword.Role.Name);
            foreach (var phrase in keyword.Phrases)
            {
                foreach (var problem in phrase.Problems)
                    yield return DataTestVocabularyLog<TOwner>.PhraseUnreadable(logger, keyword.Name, phrase.Pattern, problem);
            }
        }
    }

    // Why the words are keyed without regard to case: Gherkin matches a keyword by its case, and two keywords whose words differ only by case read
    // as one to the person writing the feature. TryGetKeyword then asks the parser's exact match.
    private static Dictionary<string, IDataTestKeyword> LanguageWords<TOwner>(List<IDataTestKeyword> keywords, string language, GherkinDialect gherkin,
        DataTestDialectWords dialectWords, List<IGenericMessage> problems, ILogger<TOwner> logger)
    {
        var structural = DataTestStructuralWords.All(gherkin);
        var words = new Dictionary<string, IDataTestKeyword>(StringComparer.OrdinalIgnoreCase);
        foreach (var keyword in keywords)
        {
            foreach (var word in keyword.WordsIn(language))
            {
                if (string.IsNullOrWhiteSpace(word))
                    problems.Add(DataTestVocabularyLog<TOwner>.WordEmpty(logger, keyword.Name, language));
                else if (structural.TryGetValue(word, out var structure))
                    problems.Add(DataTestVocabularyLog<TOwner>.WordIsStructural(logger, keyword.Name, word, structure, language));
                else if (words.TryGetValue(word, out var other))
                    problems.Add(DataTestVocabularyLog<TOwner>.WordCollides(logger, keyword.Name, other.Name, word, language));
                else
                {
                    words[word] = keyword;
                    keyword.Role.Place(dialectWords, word);
                }
            }
        }

        return words;
    }
}
