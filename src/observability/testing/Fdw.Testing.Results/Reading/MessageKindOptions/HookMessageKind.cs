using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Fdw.Collections.Attributes;

namespace Fdw.Testing.Results.Reading.MessageKindOptions;

/// <summary>A hook, kept by its id.</summary>
[TypeOption(typeof(CucumberMessageKinds), "Hook")]
[ExcludeFromCodeCoverage]
public sealed class HookMessageKind : MessageKindBase
{
    /// <summary>Initializes a new instance of the <see cref="HookMessageKind"/> class.</summary>
    public HookMessageKind()
        : base("Hook", "hook")
    {
    }

    /// <inheritdoc />
    public override void Take(CucumberFile file, JsonElement message)
    {
        if (JsonText.Of(message, "id") is { } id)
        {
            file.Hooks[id] = message;
        }
    }
}
