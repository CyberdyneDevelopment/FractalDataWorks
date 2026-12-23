using System.Reflection;

namespace Fdw.Testing.DataTests.Xunit;

/// <summary>A feature file as a generated test class holds it.</summary>
public sealed class DataTestFeatureFile
{
    /// <summary>Initializes a new instance of the <see cref="DataTestFeatureFile"/> class.</summary>
    /// <param name="tests">The test assembly, which declares the connection.</param>
    /// <param name="uri">The file's path from its project.</param>
    /// <param name="text">The file's text.</param>
    /// <param name="language">The language of a file with no language line.</param>
    /// <param name="messagesFolder">Where the run's Cucumber Messages are written.</param>
    public DataTestFeatureFile(Assembly tests, string uri, string text, string language, string messagesFolder)
    {
        Tests = tests;
        Uri = uri;
        Text = text;
        Language = language;
        MessagesFolder = messagesFolder;
    }

    /// <summary>Gets the test assembly.</summary>
    public Assembly Tests { get; }

    /// <summary>Gets the file's path from its project.</summary>
    public string Uri { get; }

    /// <summary>Gets the file's text.</summary>
    public string Text { get; }

    /// <summary>Gets the language of a file with no language line.</summary>
    public string Language { get; }

    /// <summary>Gets where the run's Cucumber Messages are written.</summary>
    public string MessagesFolder { get; }
}
