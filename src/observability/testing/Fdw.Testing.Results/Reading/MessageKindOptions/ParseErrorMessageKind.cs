using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Fdw.Collections.Attributes;

namespace Fdw.Testing.Results.Reading.MessageKindOptions;

/// <summary>A feature file that did not parse, with the parser's error.</summary>
[TypeOption(typeof(CucumberMessageKinds), "ParseError")]
[ExcludeFromCodeCoverage]
public sealed class ParseErrorMessageKind : MessageKindBase
{
    /// <summary>Initializes a new instance of the <see cref="ParseErrorMessageKind"/> class.</summary>
    public ParseErrorMessageKind()
        : base("ParseError", "parseError")
    {
    }

    /// <inheritdoc />
    public override void Take(CucumberFile file, JsonElement message)
    {
        file.ParseErrors.Add((JsonText.Child(message, "source", out var source) ? JsonText.Of(source, "uri") ?? string.Empty : string.Empty, JsonText.Of(message, "message") ?? string.Empty));
    }
}
