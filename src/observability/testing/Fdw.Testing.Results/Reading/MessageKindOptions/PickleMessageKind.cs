using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Fdw.Collections.Attributes;

namespace Fdw.Testing.Results.Reading.MessageKindOptions;

/// <summary>A scenario (one row of an Outline), kept in the order the file declares it.</summary>
[TypeOption(typeof(CucumberMessageKinds), "Pickle")]
[ExcludeFromCodeCoverage]
public sealed class PickleMessageKind : MessageKindBase
{
    /// <summary>Initializes a new instance of the <see cref="PickleMessageKind"/> class.</summary>
    public PickleMessageKind()
        : base("Pickle", "pickle")
    {
    }

    /// <inheritdoc />
    public override void Take(CucumberFile file, JsonElement message)
    {
        file.Pickles.Add(message);
    }
}
