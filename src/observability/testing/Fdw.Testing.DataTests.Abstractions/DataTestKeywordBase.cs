using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Collections;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Testing.DataTests.Abstractions.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>
/// Base class for data test keywords. The keyword's name is <see cref="TypeOptionBase{TKey,T}.Name"/>. An option states its role, its words and
/// its phrases; reading a step by the first phrase that matches it is done here.
/// </summary>
/// <remarks>
/// Why the role and the phrases are members, not constructor arguments: they are, or hold, other collections' options, and reading one closes
/// that collection. Read on first use, they are read after every assembly has registered its options. The words are plain data and are passed in.
/// </remarks>
public abstract class DataTestKeywordBase : TypeOptionBase<DataTestKeywordBase>, IDataTestKeyword
{
    /// <summary>Initializes a new instance of the <see cref="DataTestKeywordBase"/> class.</summary>
    /// <param name="name">The keyword's name.</param>
    /// <param name="words">The words the keyword is written with, each in its language.</param>
    /// <param name="wordsInEveryLanguage">The words it is written with in every language, as <c>*</c>; empty for most keywords.</param>
    protected DataTestKeywordBase(string name, IReadOnlyList<DataTestKeywordWord> words, IReadOnlyList<string> wordsInEveryLanguage)
        : base(name)
    {
        Words = words;
        WordsInEveryLanguage = wordsInEveryLanguage;
    }

    /// <inheritdoc />
    public abstract IDataTestStepRole Role { get; }

    /// <summary>Gets the words the keyword is written with, each in its language.</summary>
    public IReadOnlyList<DataTestKeywordWord> Words { get; }

    /// <summary>Gets the words the keyword is written with in every language, as <c>*</c>.</summary>
    public IReadOnlyList<string> WordsInEveryLanguage { get; }

    /// <inheritdoc />
    public abstract IReadOnlyList<DataTestPhrase> Phrases { get; }

    /// <inheritdoc />
    public IReadOnlyList<string> Languages => [.. Words.Select(word => word.Language).Distinct(StringComparer.Ordinal)];

    /// <inheritdoc />
    public IReadOnlyList<IDataTestParameter> Parameters => [.. Phrases.SelectMany(phrase => phrase.Parameters).Distinct()];

    /// <inheritdoc />
    public IReadOnlyList<string> WordsIn(string language)
        => [.. Words.Where(word => string.Equals(word.Language, language, StringComparison.Ordinal)).Select(word => word.Word), .. WordsInEveryLanguage];

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public virtual Result<IDataTestStep> Parse(DataTestStepText text, ILogger logger)
    {
        foreach (var phrase in Phrases)
        {
            if (phrase.TryMatch(text.Text, out var captures)) return phrase.Read(Name, captures, text, logger.ForOwner<DataTestPhrase>());
        }

        return Failure.From(DataTestGrammarLog<DataTestKeywordBase>.NoPhraseReads(
            logger.ForOwner<DataTestKeywordBase>(), Name, text.Text, string.Join("; ", Phrases.Select(phrase => phrase.Pattern))));
    }
}
