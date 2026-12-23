using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Fdw.Collections.Attributes;

namespace Fdw.Testing.Results.Reading.MessageKindOptions;

/// <summary>A feature file's parsed document, kept by its uri.</summary>
[TypeOption(typeof(CucumberMessageKinds), "GherkinDocument")]
[ExcludeFromCodeCoverage]
public sealed class GherkinDocumentMessageKind : MessageKindBase
{
    /// <summary>Initializes a new instance of the <see cref="GherkinDocumentMessageKind"/> class.</summary>
    public GherkinDocumentMessageKind()
        : base("GherkinDocument", "gherkinDocument")
    {
    }

    /// <inheritdoc />
    public override void Take(CucumberFile file, JsonElement message)
    {
        if (JsonText.Of(message, "uri") is { } uri)
        {
            file.Documents[uri] = message;
        }
    }
}
