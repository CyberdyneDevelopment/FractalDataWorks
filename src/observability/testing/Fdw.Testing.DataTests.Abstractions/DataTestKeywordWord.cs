namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>A word a data test keyword is written with, in one language: <c>Given</c> in <c>en</c>, <c>Soit</c> in <c>fr</c>.</summary>
public sealed class DataTestKeywordWord
{
    /// <summary>Initializes a new instance of the <see cref="DataTestKeywordWord"/> class.</summary>
    /// <param name="language">The language, as Gherkin's <c># language:</c> header states it.</param>
    /// <param name="word">The word, as a person writes it, with no trailing space.</param>
    public DataTestKeywordWord(string language, string word)
    {
        Language = language;
        Word = word;
    }

    /// <summary>Gets the language.</summary>
    public string Language { get; }

    /// <summary>Gets the word.</summary>
    public string Word { get; }
}
