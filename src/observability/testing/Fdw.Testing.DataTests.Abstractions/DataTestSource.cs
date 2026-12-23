namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>A data test's feature text to read, with where it came from and the language it is written in.</summary>
public sealed class DataTestSource
{
    /// <summary>Initializes a new instance of the <see cref="DataTestSource"/> class.</summary>
    /// <param name="uri">Where the text came from, as a suite's name or a file's path; carried into the Cucumber messages.</param>
    /// <param name="text">The feature text.</param>
    /// <param name="language">The language the text is in when it has no <c># language:</c> header; the caller states it.</param>
    public DataTestSource(string uri, string text, string language)
    {
        Uri = uri;
        Text = text;
        Language = language;
    }

    /// <summary>Gets where the text came from.</summary>
    public string Uri { get; }

    /// <summary>Gets the feature text.</summary>
    public string Text { get; }

    /// <summary>Gets the language of a text with no <c># language:</c> header.</summary>
    public string Language { get; }
}
