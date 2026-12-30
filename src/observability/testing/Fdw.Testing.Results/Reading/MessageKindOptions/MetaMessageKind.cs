using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Fdw.Collections.Attributes;

namespace Fdw.Testing.Results.Reading.MessageKindOptions;

/// <summary>The run's meta message: the formatter that wrote the file and the protocol version.</summary>
[TypeOption(typeof(CucumberMessageKinds), "Meta")]
[ExcludeFromCodeCoverage]
public sealed class MetaMessageKind : MessageKindBase
{
    /// <summary>Initializes a new instance of the <see cref="MetaMessageKind"/> class.</summary>
    public MetaMessageKind()
        : base("Meta", "meta")
    {
    }

    /// <inheritdoc />
    public override void Take(CucumberFile file, JsonElement message)
    {
        file.Meta = message;
    }
}
