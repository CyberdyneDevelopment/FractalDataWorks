using Gherkin;
using Gherkin.Ast;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>
/// Hands the Cucumber Gherkin parser the dialects the data test keywords build (FDW-9686). A feature in a language no keyword states words for is
/// refused by the parser, as Gherkin refuses a language it does not know.
/// </summary>
internal sealed class DataTestDialectProvider : IGherkinDialectProvider
{
    private readonly DataTestVocabulary _vocabulary;
    private readonly string _language;

    /// <summary>Initializes a new instance of the <see cref="DataTestDialectProvider"/> class.</summary>
    /// <param name="vocabulary">The keywords' vocabulary.</param>
    /// <param name="language">The language a feature with no <c># language:</c> header is in; one the vocabulary reads.</param>
    public DataTestDialectProvider(DataTestVocabulary vocabulary, string language)
    {
        _vocabulary = vocabulary;
        _language = language;
    }

    /// <inheritdoc />
    public GherkinDialect DefaultDialect => GetDialect(_language, location: null);

    /// <inheritdoc />
    public GherkinDialect GetDialect(string language, Location? location)
        => _vocabulary.Reads(language) ? _vocabulary.DialectFor(language) : throw new NoSuchLanguageException(language, location);
}
